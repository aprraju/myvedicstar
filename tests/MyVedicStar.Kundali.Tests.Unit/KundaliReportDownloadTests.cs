using System.Security.Claims;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using MyVedicStar.API.Contracts;
using MyVedicStar.Kundali.Business;
using MyVedicStar.Kundali.Shared;
using MyVedicStar.Shared.Exceptions;
using MyVedicStar.VedicProfiles.Shared;
using NSubstitute;
using Xunit;

namespace MyVedicStar.Kundali.Tests.Unit;

/// <summary>
/// KUN-17 report production and download: the dependency-free PDF writer, the stored byte producer, and the facade's
/// ownership, readiness and lease rules on the download path.
/// </summary>
public sealed class KundaliReportDownloadTests
{
    private static readonly DateTimeOffset Now = new FixedClock().GetUtcNow();
    private static readonly CancellationToken Token = CancellationToken.None;

    private readonly ClaimsPrincipal user = new(new ClaimsIdentity([], "test"));
    private readonly Guid accountId = Guid.NewGuid();
    private readonly Guid profileId = Guid.NewGuid();
    private readonly IKundaliProfileReader profiles = Substitute.For<IKundaliProfileReader>();
    private readonly IKundaliReportStore reportStore = Substitute.For<IKundaliReportStore>();
    private readonly IKundaliReportRenderer reportRenderer = Substitute.For<IKundaliReportRenderer>();
    private readonly InMemoryDocuments documents = new();

    public KundaliReportDownloadTests()
    {
        profiles.GetRegisteredAccountIdAsync(user, Token).Returns(accountId);
        profiles.GetSnapshotAsync(user, profileId, Token).Returns(
            new KundaliInputSnapshot(new DateOnly(1990, 4, 12), BirthTimeMode.Known, new TimeOnly(6, 15, 0),
                new TimeOnly(6, 15, 0), new TimeOnly(6, 15, 0), 13.0827m, 80.2707m, "Asia/Kolkata", 3));
        profiles.GetDisplayAsync(user, profileId, Token).Returns(new KundaliProfileDisplay("Asha",
            new DateOnly(1990, 4, 12), BirthTimeMode.Known, new TimeOnly(6, 15, 0), new TimeOnly(6, 15, 0),
            new TimeOnly(6, 15, 0), "Chennai", 13.0827m, 80.2707m, "Asia/Kolkata"));
    }

    /// <summary>Every port the facade needs, with the report ports under test; the rest are inert substitutes.</summary>
    private KundaliTestProvider Provider()
    {
        var yoga = Substitute.For<IKundaliYogaRules>();
        yoga.RulesVersion.Returns("test-rules-1");
        var interpreter = Substitute.For<IKundaliInterpretationNarrator>();
        interpreter.IsEnabled.Returns(false);
        return KundaliTestProvider.Create()
            .With(profiles)
            .With(Substitute.For<IKundaliRepository>())
            .With(Substitute.For<IKundaliAlertRepository>())
            .With(Substitute.For<IKundaliAstronomyMetadataReader>())
            .With(Substitute.For<IKundaliCalculationEngine>())
            .With<IKundaliYogaRules>(yoga)
            .With<IKundaliInterpretationNarrator>(interpreter)
            .With<IKundaliAshtakootaRules>(new KundaliAshtakootaTestAdapter())
            .With(Substitute.For<IKundaliResultCache>());
    }

    private IKundaliFacade Facade() => Provider()
        .With<IKundaliReportStore>(reportStore)
        .With<IKundaliReportRenderer>(reportRenderer)
        .With<IKundaliReportDocumentStore>(documents)
        .BuildFacade();

    private KundaliReport Report(Guid reportId, string status = KundaliReportStatus.Ready,
        string? reference = "kundali-reports/doc.pdf") =>
        new(reportId, profileId, KundaliReportVariants.Short, [KundaliSections.Overview], status, 3, Now.AddMinutes(-1),
            status is KundaliReportStatus.Ready or KundaliReportStatus.Failed ? Now : null, reference, null, []);

    // ---------------------------------------------------------------------------------------------- download path

    [Fact]
    public async Task A_report_the_caller_does_not_own_is_not_found()
    {
        // The store's owner-scoped lookup answers null for a foreign report exactly as for a missing one.
        var reportId = Guid.NewGuid();
        reportStore.FindAsync(accountId, profileId, reportId, Token).Returns((KundaliReport?)null);
        documents.Put("kundali-reports/doc.pdf", "%PDF-foreign");

        await Assert.ThrowsAsync<ResourceNotFoundException>(() =>
            Facade().DownloadReportAsync(user, profileId, reportId, Now.AddMinutes(10), Token));
    }

    [Theory]
    [InlineData(KundaliReportStatus.Queued)]
    [InlineData(KundaliReportStatus.Failed)]
    public async Task A_report_with_no_document_yet_is_not_found(string status)
    {
        var reportId = Guid.NewGuid();
        reportStore.FindAsync(accountId, profileId, reportId, Token).Returns(Report(reportId, status, reference: null));

        var error = await Assert.ThrowsAsync<ResourceNotFoundException>(() =>
            Facade().DownloadReportAsync(user, profileId, reportId, Now.AddMinutes(10), Token));
        Assert.Equal(KundaliErrors.ReportDocumentNotFound, error.PublicMessage);
    }

    [Fact]
    public async Task A_ready_report_whose_document_is_gone_is_not_found_rather_than_an_empty_file()
    {
        var reportId = Guid.NewGuid();
        reportStore.FindAsync(accountId, profileId, reportId, Token).Returns(Report(reportId));

        await Assert.ThrowsAsync<ResourceNotFoundException>(() =>
            Facade().DownloadReportAsync(user, profileId, reportId, Now.AddMinutes(10), Token));
    }

    [Fact]
    public async Task A_link_without_a_lease_is_a_validation_failure()
    {
        var reportId = Guid.NewGuid();
        reportStore.FindAsync(accountId, profileId, reportId, Token).Returns(Report(reportId));

        await Assert.ThrowsAsync<ValidationException>(() =>
            Facade().DownloadReportAsync(user, profileId, reportId, null, Token));
    }

    [Fact]
    public async Task A_lease_longer_than_the_issue_window_could_not_have_been_issued_and_is_refused()
    {
        var reportId = Guid.NewGuid();
        reportStore.FindAsync(accountId, profileId, reportId, Token).Returns(Report(reportId));

        await Assert.ThrowsAsync<ValidationException>(() =>
            Facade().DownloadReportAsync(user, profileId, reportId, Now.AddDays(1), Token));
    }

    [Fact]
    public async Task An_expired_lease_reports_expiry_and_serves_nothing()
    {
        var reportId = Guid.NewGuid();
        reportStore.FindAsync(accountId, profileId, reportId, Token).Returns(Report(reportId));
        documents.Put("kundali-reports/doc.pdf", "%PDF-1.4 body");

        var expiry = Now.AddSeconds(-1);
        var download = await Facade().DownloadReportAsync(user, profileId, reportId, expiry, Token);

        Assert.True(download.IsExpired);
        Assert.Null(download.Document);
        Assert.Equal(expiry, download.ExpiredAtUtc);
    }

    [Fact]
    public async Task A_live_lease_streams_the_stored_document_with_a_neutral_file_name()
    {
        var reportId = Guid.NewGuid();
        reportStore.FindAsync(accountId, profileId, reportId, Token).Returns(Report(reportId));
        documents.Put("kundali-reports/doc.pdf", "%PDF-1.4 body");

        var download = await Facade().DownloadReportAsync(user, profileId, reportId,
            Now + KundaliReportDownloadLease.IssueWindow, Token);

        Assert.False(download.IsExpired);
        Assert.Equal(KundaliReportDocumentFormats.PdfContentType, download.Document!.ContentType);
        Assert.Equal("kundali-report-short-r3.pdf", download.FileName);
        using var reader = new StreamReader(download.Document.Content);
        Assert.Equal("%PDF-1.4 body", await reader.ReadToEndAsync());
    }

    // -------------------------------------------------------------------------------------------- lease issuing

    [Fact]
    public async Task A_ready_report_read_carries_a_lease_of_one_issue_window_and_never_the_internal_reference()
    {
        var reportId = Guid.NewGuid();
        reportStore.FindAsync(accountId, profileId, reportId, Token).Returns(Report(reportId));

        var report = await Facade().GetReportAsync(user, profileId, reportId, Token);
        Assert.Equal(Now + KundaliReportDownloadLease.IssueWindow, report.DownloadExpiresAtUtc);

        var response = KundaliReportResponse.From(report, ready =>
            $"/api/v1/kundali/{ready.ProfileId}/reports/{ready.ReportId}/download?expires={ready.DownloadExpiresAtUtc!.Value.ToUnixTimeSeconds()}");
        Assert.DoesNotContain("kundali-reports/", response.DownloadUrl, StringComparison.Ordinal);
        Assert.EndsWith("?expires=" + (Now + KundaliReportDownloadLease.IssueWindow).ToUnixTimeSeconds(),
            response.DownloadUrl, StringComparison.Ordinal);

        // Without a link builder nothing is published: the stored reference cannot leak through the mapping.
        Assert.Null(KundaliReportResponse.From(report).DownloadUrl);
    }

    [Fact]
    public async Task A_report_that_is_not_ready_carries_no_lease()
    {
        var reportId = Guid.NewGuid();
        reportStore.FindAsync(accountId, profileId, reportId, Token)
            .Returns(Report(reportId, KundaliReportStatus.Failed, reference: null));

        var report = await Facade().GetReportAsync(user, profileId, reportId, Token);
        Assert.Null(report.DownloadExpiresAtUtc);
        Assert.Null(KundaliReportResponse.From(report, _ => "/x").DownloadUrl);
    }

    // ---------------------------------------------------------------------------------------------- request path

    [Fact]
    public async Task A_repeat_of_a_ready_request_is_returned_without_rendering_again()
    {
        var reportId = Guid.NewGuid();
        reportStore.EnqueueAsync(accountId, profileId, Arg.Any<KundaliReportRequest>(), 3, Arg.Any<TimeProvider>(),
            Token).Returns(Report(reportId));
        reportRenderer.IsAvailable.Returns(true);
        reportRenderer.IsCurrent(Arg.Any<string>()).Returns(true);

        var report = await Facade().RequestReportAsync(user, profileId,
            new KundaliReportRequest(KundaliReportVariants.Short, [KundaliSections.Overview]), Token);

        Assert.Equal(KundaliReportStatus.Ready, report.Status);
        Assert.NotNull(report.DownloadExpiresAtUtc);
        await reportRenderer.DidNotReceiveWithAnyArgs().RenderAsync(default, default, default!, default, default,
            default);
    }

    [Fact]
    public async Task A_ready_report_from_an_earlier_layout_is_rendered_again_and_its_old_document_removed()
    {
        var reportId = Guid.NewGuid();
        var ready = Report(reportId);
        var previous = ready.DownloadUrl!;
        await documents.SaveAsync(previous, new byte[] { 1 }, KundaliReportDocumentFormats.PdfContentType, Token);
        reportStore.EnqueueAsync(accountId, profileId, Arg.Any<KundaliReportRequest>(), 3, Arg.Any<TimeProvider>(),
            Token).Returns(ready);
        reportRenderer.IsAvailable.Returns(true);
        reportRenderer.IsCurrent(previous).Returns(false);
        reportRenderer.RenderAsync(default, default, default!, default, default, default).ReturnsForAnyArgs(
            new KundaliReportRenderResult(true, "kundali-reports/new.v3.pdf", [], null));
        reportStore.SettleAsync(default, default, default, default!, default, default, default!, default!, default)
            .ReturnsForAnyArgs(ready with { DownloadUrl = "kundali-reports/new.v3.pdf" });

        await Facade().RequestReportAsync(user, profileId,
            new KundaliReportRequest(KundaliReportVariants.Short, [KundaliSections.Overview]), Token);

        await reportRenderer.ReceivedWithAnyArgs(1).RenderAsync(default, default, default!, default, default,
            default);
        Assert.False(documents.Contains(previous));
    }

    [Fact]
    public async Task Generation_hands_the_renderer_the_report_id_profile_name_and_every_selected_section()
    {
        var reportId = Guid.NewGuid();
        var queued = Report(reportId, KundaliReportStatus.Queued, reference: null) with
        {
            Sections = [KundaliSections.Overview, KundaliSections.Planets, KundaliSections.Dashas]
        };
        reportStore.EnqueueAsync(accountId, profileId, Arg.Any<KundaliReportRequest>(), 3, Arg.Any<TimeProvider>(),
            Token).Returns(queued);
        reportRenderer.IsAvailable.Returns(true);
        KundaliReportRenderContext? seen = null;
        reportRenderer.RenderAsync(accountId, profileId, Arg.Any<KundaliReportRequest>(), 3, Token,
                Arg.Do<KundaliReportRenderContext?>(context => seen = context))
            .Returns(new KundaliReportRenderResult(true, "kundali-reports/x.pdf", [], null));
        reportStore.SettleAsync(accountId, profileId, reportId, KundaliReportStatus.Ready, "kundali-reports/x.pdf",
                null, Arg.Any<IReadOnlyList<KundaliReportFailure>>(), Arg.Any<TimeProvider>(), Token)
            .Returns(queued with { Status = KundaliReportStatus.Ready, DownloadUrl = "kundali-reports/x.pdf" });

        var report = await Facade().RequestReportAsync(user, profileId,
            new KundaliReportRequest(KundaliReportVariants.Short,
                [KundaliSections.Overview, KundaliSections.Planets, KundaliSections.Dashas]), Token);

        Assert.Equal(KundaliReportStatus.Ready, report.Status);
        Assert.NotNull(seen);
        Assert.Equal(reportId, seen!.ReportId);
        Assert.Equal("Asha", seen.ProfileName);
        Assert.Equal(
            new[] { KundaliSections.Overview, KundaliSections.Planets, KundaliSections.Dashas }.Order(StringComparer.Ordinal),
            seen.Sections.Keys.Order(StringComparer.Ordinal));
    }

    [Fact]
    public async Task Deleting_a_profile_removes_its_report_documents_and_records()
    {
        // No record points at the second one, as after a cancelled request or a failed second attempt.
        var folder = $"kundali-reports/{accountId:N}/{profileId:N}/";
        var other = $"kundali-reports/{accountId:N}/{Guid.NewGuid():N}/a.pdf";
        documents.Put(folder + "a.v3.pdf", "%PDF");
        documents.Put(folder + "forgotten.pdf", "%PDF");
        documents.Put(other, "%PDF");

        await Facade().DeleteForProfileAsync(user, profileId, Token);

        Assert.False(documents.Contains(folder + "a.v3.pdf"));
        Assert.False(documents.Contains(folder + "forgotten.pdf"));
        Assert.True(documents.Contains(other));
        await reportStore.Received(1).DeleteForProfileAsync(accountId, profileId, Token);
    }

    /// <summary>The profile is deleted while its report is being made: the document is saved after the deletion looked
    /// for documents, so the request itself has to remove it.</summary>
    [Theory]
    [InlineData(false, false)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    public async Task A_report_whose_profile_was_deleted_meanwhile_leaves_no_document(bool cancelled, bool renderFails)
    {
        var reportId = Guid.NewGuid();
        var saved = $"kundali-reports/{accountId:N}/{profileId:N}/{reportId:N}.v3.pdf";
        using var request = new CancellationTokenSource();
        var newer = $"kundali-reports/{accountId:N}/{profileId:N}/{Guid.NewGuid():N}.v3.pdf";
        documents.Put(newer, "%PDF");
        var wasSaved = false;
        ArrangeReport(reportId, () =>
        {
            documents.Put(saved, "%PDF");
            wasSaved = true;
            if (cancelled) request.Cancel();
            if (renderFails) throw new InvalidOperationException("render failed");
            return new KundaliReportRenderResult(true, saved, [], null);
        });
        reportStore.FindAsync(accountId, profileId, reportId, Arg.Any<CancellationToken>()).Returns((KundaliReport?)null);

        var call = () => Facade().RequestReportAsync(user, profileId,
            new KundaliReportRequest(KundaliReportVariants.Short, [KundaliSections.Overview]), request.Token);

        if (cancelled) await Assert.ThrowsAnyAsync<OperationCanceledException>(call);
        else await Assert.ThrowsAsync<ResourceNotFoundException>(call);
        Assert.True(wasSaved);
        Assert.False(documents.Contains(saved));
        Assert.True(documents.Contains(newer));
    }

    [Fact]
    public async Task A_failure_while_the_record_still_exists_keeps_the_document_and_the_error()
    {
        var reportId = Guid.NewGuid();
        var saved = $"kundali-reports/{accountId:N}/{profileId:N}/{reportId:N}.v3.pdf";
        ArrangeReport(reportId, () =>
        {
            documents.Put(saved, "%PDF");
            return new KundaliReportRenderResult(true, saved, [], null);
        });
        reportStore.FindAsync(accountId, profileId, reportId, Arg.Any<CancellationToken>())
            .Returns(Report(reportId, KundaliReportStatus.Queued, reference: null));

        await Assert.ThrowsAsync<InvalidOperationException>(() => Facade().RequestReportAsync(user, profileId,
            new KundaliReportRequest(KundaliReportVariants.Short, [KundaliSections.Overview]), Token));

        Assert.True(documents.Contains(saved));
    }

    /// <summary>A queued report whose record cannot be settled any more.</summary>
    private void ArrangeReport(Guid reportId, Func<KundaliReportRenderResult> render)
    {
        profiles.GetRegisteredAccountIdAsync(user, Arg.Any<CancellationToken>()).Returns(accountId);
        profiles.GetSnapshotAsync(user, profileId, Arg.Any<CancellationToken>()).Returns(
            new KundaliInputSnapshot(new DateOnly(1990, 4, 12), BirthTimeMode.Known, new TimeOnly(6, 15, 0),
                new TimeOnly(6, 15, 0), new TimeOnly(6, 15, 0), 13.0827m, 80.2707m, "Asia/Kolkata", 3));
        profiles.GetDisplayAsync(user, profileId, Arg.Any<CancellationToken>()).Returns(new KundaliProfileDisplay("Asha",
            new DateOnly(1990, 4, 12), BirthTimeMode.Known, new TimeOnly(6, 15, 0), new TimeOnly(6, 15, 0),
            new TimeOnly(6, 15, 0), "Chennai", 13.0827m, 80.2707m, "Asia/Kolkata"));
        reportStore.EnqueueAsync(default, default, default!, default, default!, default)
            .ReturnsForAnyArgs(Report(reportId, KundaliReportStatus.Queued, reference: null));
        reportRenderer.IsAvailable.Returns(true);
        reportRenderer.RenderAsync(default, default, default!, default, default, default)
            .ReturnsForAnyArgs(_ => Task.FromResult(render()));
        reportStore.SettleAsync(default, default, default, default!, default, default, default!, default!, default)
            .ReturnsForAnyArgs(call =>
            {
                call.Arg<CancellationToken>().ThrowIfCancellationRequested();
                return Task.FromException<KundaliReport>(new InvalidOperationException("Report disappeared"));
            });
    }

    // ----------------------------------------------------------------------------------------- byte production

    [Fact]
    public async Task The_stored_producer_writes_a_pdf_named_by_the_report_id()
    {
        var reportId = Guid.NewGuid();
        var producer = new KundaliStoredPdfReportBytes(documents);
        var plan = KundaliShortReportPlan.ForVariant(KundaliReportVariants.Short,
            new KundaliReportRequest(KundaliReportVariants.Short, [KundaliSections.Overview]), accountId, profileId, 3,
            Now, new KundaliReportRenderContext(reportId, "Asha", new Dictionary<string, KundaliReportSectionContent>()));

        var reference = await producer.ProduceAsync(plan, Token);

        Assert.Equal($"kundali-reports/{accountId:N}/{profileId:N}/{reportId:N}.v3.pdf", reference);
        Assert.True(producer.IsCurrent(reference));
        Assert.False(producer.IsCurrent($"kundali-reports/{accountId:N}/{profileId:N}/{reportId:N}.pdf"));
        Assert.StartsWith("%PDF-1.4", documents.Text(reference), StringComparison.Ordinal);
        Assert.Equal(KundaliReportDocumentFormats.PdfContentType, documents.ContentType(reference));
    }

    [Fact]
    public void The_stored_producer_is_unavailable_without_document_storage()
    {
        var unavailable = Substitute.For<IKundaliReportDocumentStore>();
        unavailable.IsAvailable.Returns(false);

        Assert.False(new KundaliStoredPdfReportBytes(unavailable).CanProduceBytes);
        Assert.True(new KundaliStoredPdfReportBytes(documents).CanProduceBytes);
    }

    [Fact]
    public void A_host_with_no_document_store_still_reports_renderer_unavailable()
    {
        // The composed producer is the stored PDF one; with only the Business fallback store it must not claim bytes.
        var provider = Provider().Build();
        using var scope = provider.CreateScope();
        var renderer = (IKundaliReportRenderer)scope.ServiceProvider.GetService(typeof(IKundaliReportRenderer))!;

        Assert.False(renderer.IsAvailable);
    }

    [Fact]
    public async Task Selected_sections_without_content_are_reported_empty()
    {
        var renderer = new KundaliDetailedReportRenderer(new KundaliStoredPdfReportBytes(documents), new FixedClock());
        var context = new KundaliReportRenderContext(Guid.NewGuid(), null,
            new Dictionary<string, KundaliReportSectionContent>
            {
                [KundaliSections.Overview] = new(KundaliSections.Overview, [new KundaliReportLine(0, "Lagna: Aries")]),
                [KundaliSections.Yogas] = new(KundaliSections.Yogas, []),
            });

        var result = await renderer.RenderAsync(accountId, profileId,
            new KundaliReportRequest(KundaliReportVariants.Detailed, [KundaliSections.Overview, KundaliSections.Yogas,
                KundaliSections.Bala]), 3, Token, context);

        Assert.True(result.Succeeded);
        Assert.Equal([KundaliSections.Yogas, KundaliSections.Bala], result.EmptySections);
    }

    // ----------------------------------------------------------------------------------------------- PDF writer

    [Fact]
    public void The_writer_produces_a_structurally_valid_pdf_with_a_correct_cross_reference_table()
    {
        var bytes = KundaliReportPdfWriter.Write(PlanWithContent(lines: 400));
        var text = Encoding.Latin1.GetString(bytes);

        Assert.StartsWith("%PDF-1.4", text, StringComparison.Ordinal);
        Assert.EndsWith("%%EOF\n", text, StringComparison.Ordinal);

        var startxref = long.Parse(text[(text.LastIndexOf("startxref\n", StringComparison.Ordinal) + 10)..]
            .Split('\n')[0], System.Globalization.CultureInfo.InvariantCulture);
        Assert.StartsWith("xref", text[(int)startxref..], StringComparison.Ordinal);

        var entries = text[(int)startxref..].Split('\n').Skip(3).TakeWhile(line => line.EndsWith(" n ", StringComparison.Ordinal))
            .ToArray();
        Assert.True(entries.Length > 6, "400 lines must paginate onto more than one page.");
        for (var index = 0; index < entries.Length; index++)
        {
            var offset = int.Parse(entries[index][..10], System.Globalization.CultureInfo.InvariantCulture);
            Assert.StartsWith($"{index + 1} 0 obj", text[offset..], StringComparison.Ordinal);
        }
    }

    [Fact]
    public void The_writer_prints_sections_withheld_sections_and_empty_sections_explicitly()
    {
        var text = Encoding.Latin1.GetString(KundaliReportPdfWriter.Write(PlanWithContent(lines: 2)));

        Assert.Contains("(Kundali report)", text, StringComparison.Ordinal);
        Assert.Contains("(Prepared for)", text, StringComparison.Ordinal);
        Assert.Contains("(Asha)", text, StringComparison.Ordinal);
        Assert.Contains("(Contents)", text, StringComparison.Ordinal);
        Assert.Contains("(Overview)", text, StringComparison.Ordinal);
        Assert.Contains("(Line 1)", text, StringComparison.Ordinal);
        // Planets was selected with no content: stated, not omitted.
        Assert.Contains("(Planets)", text, StringComparison.Ordinal);
        Assert.Contains("No content was available for this section", text, StringComparison.Ordinal);
        // The short variant withholds Yogas: stated as withheld.
        Assert.Contains("(Not included in this report)", text, StringComparison.Ordinal);
        Assert.Contains("Yogas and doshas", text, StringComparison.Ordinal);
    }

    [Fact]
    public void The_writer_is_deterministic()
    {
        Assert.Equal(KundaliReportPdfWriter.Write(PlanWithContent(lines: 5)),
            KundaliReportPdfWriter.Write(PlanWithContent(lines: 5)));
    }

    [Theory]
    [InlineData("a(b)c\\d", "a\\(b\\)c\\\\d")]
    [InlineData("Śani – Rāhu", "Sani - Rahu")]
    [InlineData("12°", "12\\260")]
    [InlineData("☉", "?")]
    public void Text_is_escaped_and_transliterated_into_win_ansi(string input, string expected) =>
        Assert.Equal(expected, Encoding.ASCII.GetString(KundaliReportPdfWriter.EncodeText(input)));

    // ------------------------------------------------------------------------------------------- section text

    [Fact]
    public void A_section_record_flattens_to_labelled_indented_lines()
    {
        var lines = KundaliReportSectionFormatter.Format(new
        {
            Lagna = "Aries",
            SiderealLongitude = 12.345678,
            Retrograde = false,
            Missing = (string?)null,
            Grahas = new[] { new { Graha = "Sun", Sign = "Leo" }, new { Graha = "Moon", Sign = "Cancer" } },
            Nested = new { Reason = "birth-time-unknown" },
            Empty = Array.Empty<string>(),
        });

        Assert.Equal(
        [
            new KundaliReportLine(0, "Lagna: Aries"),
            new KundaliReportLine(0, "Sidereal longitude: 12.3457"),
            new KundaliReportLine(0, "Retrograde: no"),
            new KundaliReportLine(0, "Grahas:"),
            new KundaliReportLine(1, "- Graha: Sun; Sign: Leo"),
            new KundaliReportLine(1, "- Graha: Moon; Sign: Cancer"),
            new KundaliReportLine(0, "Nested:"),
            new KundaliReportLine(1, "Reason: birth-time-unknown"),
        ], lines);
    }

    [Fact]
    public void A_very_long_section_is_bounded_and_says_how_much_was_left_out()
    {
        var lines = KundaliReportSectionFormatter.Format(new
        {
            Rows = Enumerable.Range(0, KundaliReportSectionFormatter.MaxLinesPerSection + 10)
                .Select(index => new { Index = index }).ToArray()
        });

        Assert.Equal(KundaliReportSectionFormatter.MaxLinesPerSection + 1, lines.Count);
        Assert.Equal("(11 further lines omitted from this section.)", lines[^1].Text);
    }

    [Fact]
    public void A_failed_report_with_a_section_failure_serialises_to_the_section_code_detail_shape()
    {
        var report = Report(Guid.NewGuid(), KundaliReportStatus.Ready) with
        {
            DownloadExpiresAtUtc = Now.AddMinutes(15),
            Failures = [new KundaliReportFailure(KundaliSections.Planets, KundaliReportFailureCodes.SectionEmpty)]
        };
        var json = JsonSerializer.Serialize(KundaliReportResponse.From(report, _ => "/api/v1/x?expires=1"),
            new JsonSerializerOptions { PropertyNamingPolicy = JsonNamingPolicy.CamelCase });

        Assert.Contains("\"failures\":[{\"section\":\"planets\",\"code\":\"section-empty\",\"detail\":null}]", json,
            StringComparison.Ordinal);
    }

    private KundaliShortReportPlan PlanWithContent(int lines) =>
        KundaliShortReportPlan.ForVariant(KundaliReportVariants.Short,
            new KundaliReportRequest(KundaliReportVariants.Short, [KundaliSections.Overview, KundaliSections.Planets]),
            accountId, profileId, 3, Now,
            new KundaliReportRenderContext(Guid.Empty, "Asha", new Dictionary<string, KundaliReportSectionContent>
            {
                [KundaliSections.Overview] = new(KundaliSections.Overview,
                    Enumerable.Range(1, lines).Select(index => new KundaliReportLine(index % 3, $"Line {index}")).ToArray()),
            }));

    /// <summary>An in-memory document store standing in for blob storage.</summary>
    internal sealed class InMemoryDocuments : IKundaliReportDocumentStore
    {
        private readonly Dictionary<string, (byte[] Bytes, string ContentType)> _documents = new(StringComparer.Ordinal);

        public bool IsAvailable => true;

        public void Put(string reference, string text) =>
            _documents[reference] = (Encoding.Latin1.GetBytes(text), KundaliReportDocumentFormats.PdfContentType);

        public bool Contains(string reference) => _documents.ContainsKey(reference);

        public string Text(string reference) => Encoding.Latin1.GetString(_documents[reference].Bytes);

        public string ContentType(string reference) => _documents[reference].ContentType;

        public Task SaveAsync(string reference, ReadOnlyMemory<byte> content, string contentType,
            CancellationToken token)
        {
            _documents[reference] = (content.ToArray(), contentType);
            return Task.CompletedTask;
        }

        public Task<KundaliReportDocument?> OpenAsync(string reference, CancellationToken token) =>
            Task.FromResult(_documents.TryGetValue(reference, out var document)
                ? new KundaliReportDocument(new MemoryStream(document.Bytes), document.ContentType, document.Bytes.Length)
                : null);

        public Task DeleteAsync(string reference, CancellationToken token)
        {
            _documents.Remove(reference);
            return Task.CompletedTask;
        }

        public Task DeleteFolderAsync(string folder, CancellationToken token)
        {
            foreach (var reference in _documents.Keys.Where(x => x.StartsWith(folder, StringComparison.Ordinal)).ToArray())
                _documents.Remove(reference);
            return Task.CompletedTask;
        }
    }
}
