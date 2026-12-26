using System.Security.Claims;
using System.Text;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using MyVedicStar.Kundali.Business;
using MyVedicStar.Kundali.Shared;
using MyVedicStar.VedicProfiles.Shared;
using NSubstitute;
using Xunit;

namespace MyVedicStar.Host.Tests.Integration;

/// <summary>
/// The full Kundali report produced through the composed host: the real engine and rules behind every section, the
/// PDF writer, and in-memory stand-ins only for the profile store, the report store and document storage. Proves that
/// every chapter of the full report is filled for a real chart, which unit tests cannot, because they compose the
/// rules themselves.
/// </summary>
/// <remarks>The birth data is a synthetic chart made up for this test; it describes no real person. Set
/// <c>KUNDALI_REPORT_SAMPLE_PATH</c> to keep the produced PDF for a visual check.</remarks>
public sealed class KundaliReportContentCompositionTests
{
    private static readonly Guid AccountId = Guid.Parse("0f0e0d0c-0b0a-4909-8807-060504030201");
    private static readonly Guid ProfileId = Guid.Parse("1a2b3c4d-5e6f-4a1b-8c2d-3e4f5a6b7c8d");

    private static readonly KundaliProfileDisplay Synthetic = new("Sample Chart", new DateOnly(1990, 3, 15),
        BirthTimeMode.Known, new TimeOnly(6, 30), null, null, "Pune, India", 18.5204m, 73.8567m, "Asia/Kolkata");

    [Fact]
    public async Task The_full_report_has_a_contents_page_and_every_chapter_filled_for_a_real_chart()
    {
        var documents = new Dictionary<string, byte[]>(StringComparer.Ordinal);
        using var factory = new SharedHostTests.CombinedFactory();
        using var host = factory.WithWebHostBuilder(builder =>
        {
            builder.UseSetting("Astronomy:Provider", "analytical");
            builder.ConfigureTestServices(services => Replace(services, documents));
        });
        using var scope = host.Services.CreateScope();
        var facade = scope.ServiceProvider.GetRequiredService<IKundaliFacade>();

        var report = await facade.RequestReportAsync(new ClaimsPrincipal(new ClaimsIdentity("test")), ProfileId,
            new KundaliReportRequest(KundaliReportVariants.Detailed, [.. KundaliReportSections.Detailed]),
            CancellationToken.None);

        Assert.Equal(KundaliReportStatus.Ready, report.Status);
        Assert.Empty(report.Failures);
        var pdf = Assert.Single(documents).Value;
        if (Environment.GetEnvironmentVariable("KUNDALI_REPORT_SAMPLE_PATH") is { Length: > 0 } path)
            await File.WriteAllBytesAsync(path, pdf);

        var text = Encoding.Latin1.GetString(pdf);
        Assert.StartsWith("%PDF-1.4", text, StringComparison.Ordinal);
        Assert.Contains("(Contents)", text, StringComparison.Ordinal);
        foreach (var chapter in new[]
                 {
                     "Birth details", "Astrological overview", "Avakhada chakra", "Birth charts",
                     "Divisional charts \\(Shodashvarga\\)", "Bhava Chalit", "KP system", "Jaimini karakas", "Jaimini",
                     "Upagrahas", "Planetary positions", "Planetary friendship", "Avasthas", "Vimshottari dasha",
                     "Yogas and doshas", "Ashtakavarga", "Shadbala and Bhava Bala",
                     "Gochar - transits against your birth chart", "Transits, Sade Sati and alerts",
                     "Annual chart \\(Varshaphal\\)", "AI predictions and remedies",
                 })
        {
            // Once in the contents and once as the chapter's own title.
            var occurrences = text.Split("(" + chapter + ")").Length - 1;
            Assert.True(occurrences >= 2, $"'{chapter}' appeared {occurrences} time(s).");
        }

        Assert.Contains("(Sample Chart)", text, StringComparison.Ordinal);
        Assert.Contains("(Navamsa \\(D9\\))", text, StringComparison.Ordinal);
        Assert.Contains("(D60 Shashtiamsa)", text, StringComparison.Ordinal);
        Assert.Contains("(Sarva)", text, StringComparison.Ordinal);

        // The report speaks like the pages: no internal field names or reason codes, and predictions are announced.
        Assert.Contains("(AI predictions and remedies are coming soon.)", text, StringComparison.Ordinal);
        foreach (var unwanted in new[]
                 {
                     "Not available here", "Engine unavailable", "engine-unavailable", "Key placements",
                     "No interval in span", "Written interpretations", "Traditional remedies", "No content was available",
                 })
            Assert.DoesNotContain(unwanted, text, StringComparison.OrdinalIgnoreCase);
    }

    private static void Replace(IServiceCollection services, Dictionary<string, byte[]> documents)
    {
        var profiles = Substitute.For<IKundaliProfileReader>();
        profiles.GetRegisteredAccountIdAsync(default!, default).ReturnsForAnyArgs(AccountId);
        profiles.GetDisplayAsync(default!, default, default).ReturnsForAnyArgs(Synthetic);
        profiles.GetSnapshotAsync(default!, default, default).ReturnsForAnyArgs(new KundaliInputSnapshot(
            Synthetic.BirthDate, Synthetic.BirthTimeMode, Synthetic.BirthTime, null, null, Synthetic.Latitude,
            Synthetic.Longitude, Synthetic.TimezoneId, 1));
        profiles.GetAyanamsaAsync(default!, default).ReturnsForAnyArgs("Lahiri");

        var reports = Substitute.For<IKundaliReportStore>();
        var queued = new KundaliReport(Guid.Parse("2b3c4d5e-6f7a-4b8c-9d0e-1f2a3b4c5d6e"), ProfileId,
            KundaliReportVariants.Detailed, [.. KundaliReportSections.Detailed], KundaliReportStatus.Queued, 1,
            DateTimeOffset.UtcNow, null, null, null, []);
        reports.EnqueueAsync(default, default, default!, default, default!, default).ReturnsForAnyArgs(queued);
        reports.SettleAsync(default, default, default, default!, default, default, default!, default!, default)
            .ReturnsForAnyArgs(call => queued with
            {
                Status = call.ArgAt<string>(3),
                DownloadUrl = call.ArgAt<string?>(4),
                Failures = call.ArgAt<IReadOnlyList<KundaliReportFailure>>(6),
            });

        var store = Substitute.For<IKundaliReportDocumentStore>();
        store.IsAvailable.Returns(true);
        store.SaveAsync(default!, default, default!, default).ReturnsForAnyArgs(call =>
        {
            documents[call.ArgAt<string>(0)] = call.ArgAt<ReadOnlyMemory<byte>>(1).ToArray();
            return Task.CompletedTask;
        });

        // Account settings live in the database this host does not have; the documented defaults stand in for them.
        var metadata = Substitute.For<IKundaliAstronomyMetadataReader>();
        metadata.GetAsync(default!, default).ReturnsForAnyArgs(new KundaliAstronomyMetadata("analytical",
            "analytical", "Lahiri", "WholeSign", "Mean", "Sidereal"));
        services.RemoveAll<IKundaliAstronomyMetadataReader>();
        services.AddScoped(_ => metadata);

        // This host has no database: every DbContext-backed port the facade is built from is replaced.
        services.RemoveAll<IKundaliRepository>();
        services.AddScoped(_ => Substitute.For<IKundaliRepository>());
        services.RemoveAll<IKundaliAlertRepository>();
        services.AddScoped(_ => Substitute.For<IKundaliAlertRepository>());
        services.RemoveAll<IKundaliVarshaphalStore>();
        services.AddScoped(_ => Substitute.For<IKundaliVarshaphalStore>());
        services.RemoveAll<IKundaliResultCache>();
        services.AddScoped(_ => Substitute.For<IKundaliResultCache>());
        services.RemoveAll<IKundaliProfileReader>();
        services.AddScoped(_ => profiles);
        services.RemoveAll<IKundaliReportStore>();
        services.AddScoped(_ => reports);
        services.RemoveAll<IKundaliReportDocumentStore>();
        services.AddSingleton(store);
    }
}
