using System.Globalization;
using System.Security.Claims;
using MyVedicStar.Kundali.Shared;
using MyVedicStar.Shared.Exceptions;

namespace MyVedicStar.Kundali.Business;

/// <summary>
/// KUN-17 (api#57) reports: request, read, download and deletion. Kept in its own part of the facade so the report
/// lifecycle reads as one unit and does not share a file with the calculation sections.
/// </summary>
internal sealed partial class KundaliFacade
{
    /// <summary>How long a finished report remains downloadable. MaxValue means "until the profile is deleted", the
    /// approved default; the download lease still caps each URL at its issue window.</summary>
    private static readonly DateTimeOffset ReportLifetime = DateTimeOffset.MaxValue;

    /// <summary>Clock skew tolerated between the instance that issued a lease and the one checking it.</summary>
    private static readonly TimeSpan LeaseClockSkew = TimeSpan.FromMinutes(1);

    /// <summary>
    /// KUN-17 (api#57) report request. The request is validated against both closed vocabularies before anything is
    /// stored, the source revision is bound at request time, and generation runs inline so the caller never polls a
    /// record that no one will ever settle.
    /// </summary>
    /// <remarks>
    /// <para>Validation precedes the store for a reason: a rejected section must cost nothing and must not leave a queued
    /// record behind. The store keeps one report per (profile, revision): a repeat of a request that is already ready is
    /// returned as-is rather than rendered twice, and anything else (a failed attempt, a different variant or section
    /// set) is re-armed in place and rendered again.</para>
    /// <para>Section content is read here, through this facade's own section reads as the requesting principal, so the
    /// document shows exactly what the Kundali page shows - ownership, withheld fields and reasons included.</para>
    /// </remarks>
    public async Task<KundaliReport> RequestReportAsync(
        ClaimsPrincipal user, Guid profileId, KundaliReportRequest request, CancellationToken token)
    {
        var accountId = await profiles.GetRegisteredAccountIdAsync(user, token);
        var snapshot = await ReadOwnedSnapshotAsync(user, profileId, token);

        var validated = KundaliReportRequestValidator.Validate(request);
        var queued = await reportStore.EnqueueAsync(accountId, profileId, validated, snapshot.ProfileRevision,
            clock, token);

        var settled = queued is { Status: KundaliReportStatus.Ready, DownloadUrl: { } reference }
            && reportRenderer.IsCurrent(reference)
            ? queued
            : await ProduceAsync(user, accountId, queued, token);
        return WithDownloadLease(settled);
    }

    /// <summary>
    /// KUN-17 report read. A report the caller does not own is reported as missing, not forbidden: distinguishing the
    /// two would confirm that a report id exists for someone else's profile.
    /// </summary>
    /// <remarks>
    /// The download lease is issued here, not at generation: its expiry is the minimum of the issue window and the
    /// report's own lifetime, and an instant baked in at generation would already be wrong when a caller asked.
    /// </remarks>
    public async Task<KundaliReport> GetReportAsync(
        ClaimsPrincipal user, Guid profileId, Guid reportId, CancellationToken token)
    {
        var accountId = await profiles.GetRegisteredAccountIdAsync(user, token);
        var stored = await reportStore.FindAsync(accountId, profileId, reportId, token)
            ?? throw new ResourceNotFoundException(KundaliErrors.ReportNotFound);

        return WithDownloadLease(stored);
    }

    /// <summary>
    /// KUN-17 report download. Ownership, readiness and the lease are all re-checked against live state on every call,
    /// which is what makes revocation stateless (see <see cref="KundaliReportDownloadLease"/>).
    /// </summary>
    /// <remarks>
    /// <para><b>Not found</b>: no report, a foreign report, a report with no document yet, or a document the store no
    /// longer holds - one answer, so this route is not an existence oracle.</para>
    /// <para><b>The lease</b> travels in the link as its expiry instant. The issue instant is recovered as expiry minus
    /// the issue window and the lease rule is applied to it; an expiry further out than this server could have issued is
    /// a malformed link (400), and a lapsed one is reported as expired (410 at the API). The lease is not an access
    /// control - the bearer token and the owner-scoped lookup are - it bounds how long a copied link keeps working.</para>
    /// </remarks>
    public async Task<KundaliReportDownload> DownloadReportAsync(ClaimsPrincipal user, Guid profileId, Guid reportId,
        DateTimeOffset? leaseExpiresAtUtc, CancellationToken token)
    {
        var accountId = await profiles.GetRegisteredAccountIdAsync(user, token);
        var stored = await reportStore.FindAsync(accountId, profileId, reportId, token)
            ?? throw new ResourceNotFoundException(KundaliErrors.ReportNotFound);

        if (stored is not { Status: KundaliReportStatus.Ready, DownloadUrl: { } reference })
            throw new ResourceNotFoundException(KundaliErrors.ReportDocumentNotFound);

        var now = clock.GetUtcNow();
        if (leaseExpiresAtUtc is not { } expiresAt
            || expiresAt - KundaliReportDownloadLease.IssueWindow > now + LeaseClockSkew)
            throw new ValidationException(KundaliErrors.InvalidReportDownloadLease);

        if (!KundaliReportDownloadLease.IsReadable(expiresAt - KundaliReportDownloadLease.IssueWindow, ReportLifetime,
                now))
            return KundaliReportDownload.Expired(expiresAt);

        var document = await reportDocuments.OpenAsync(reference, token)
            ?? throw new ResourceNotFoundException(KundaliErrors.ReportDocumentNotFound);
        return KundaliReportDownload.Ready(document, DownloadFileName(stored));
    }

    /// <summary>
    /// Runs the renderer and settles the record. Every failure is a value from the closed
    /// <see cref="KundaliReportFailureCodes"/> set - never an exception message - so nothing a renderer says can reach
    /// a user as server prose.
    /// </summary>
    private async Task<KundaliReport> ProduceAsync(ClaimsPrincipal user, Guid accountId, KundaliReport queued,
        CancellationToken token)
    {
        try
        {
            return await RenderAndSettleAsync(user, accountId, queued, token);
        }
        catch (Exception)
        {
            // Only deleting the profile removes a record. If that happened meanwhile, the document that was just written
            // would outlive the profile (KUN-17). The request's token may be the reason for being here, so it cannot
            // stop the clean-up. Only this report's document goes: if the deletion failed half-way, the profile is still
            // there and may already have a newer report.
            if (await reportStore.FindAsync(accountId, queued.ProfileId, queued.ReportId, CancellationToken.None)
                is not null)
                throw;
            await reportDocuments.DeleteAsync(KundaliStoredPdfReportBytes.ReferenceFor(accountId, queued.ProfileId,
                queued.ReportId), CancellationToken.None);
            token.ThrowIfCancellationRequested();
            throw new ResourceNotFoundException(KundaliErrors.ReportNotFound);
        }
    }

    private async Task<KundaliReport> RenderAndSettleAsync(ClaimsPrincipal user, Guid accountId, KundaliReport queued,
        CancellationToken token)
    {
        if (!reportRenderer.IsAvailable)
            return await SettleFailedAsync(accountId, queued, KundaliReportFailureCodes.RendererUnavailable, token);

        KundaliReportRenderResult rendered;
        try
        {
            // Rebuilt from the stored record rather than a caller's request object: what renders must be what was
            // admitted, so a store's own copy is the only safe input here.
            var admitted = new KundaliReportRequest(queued.Variant, queued.Sections);
            var context = await ReadReportContextAsync(user, queued, token);
            rendered = await reportRenderer.RenderAsync(accountId, queued.ProfileId, admitted, queued.Revision,
                token, context);
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception)
        {
            // A renderer that throws is a generation failure, not a server error the caller can act on. The exception
            // message is deliberately not propagated: it is free text, and this contract has no field for free text.
            return await SettleFailedAsync(accountId, queued, KundaliReportFailureCodes.GenerationFailed, token);
        }

        if (!rendered.Succeeded)
            return await SettleFailedAsync(accountId, queued,
                rendered.FailureCode ?? KundaliReportFailureCodes.GenerationFailed, token);

        // Empty sections are reported alongside a ready document, so a caller can tell a short report from a complete
        // one. They do not fail the report: the sections that DID render are still worth reading.
        var failures = rendered.EmptySections
            .Select(section => new KundaliReportFailure(section, KundaliReportFailureCodes.SectionEmpty))
            .ToArray();

        var settled = await reportStore.SettleAsync(accountId, queued.ProfileId, queued.ReportId,
            KundaliReportStatus.Ready, rendered.DocumentReference, null, failures, clock, token);

        // A document from an earlier layout lives under another name; the new one replaces it, so it is removed.
        if (queued.DownloadUrl is { } previous && previous != rendered.DocumentReference)
            await reportDocuments.DeleteAsync(previous, token);
        return settled;
    }

    private Task<KundaliReport> SettleFailedAsync(Guid accountId, KundaliReport queued, string code,
        CancellationToken token) =>
        reportStore.SettleAsync(accountId, queued.ProfileId, queued.ReportId, KundaliReportStatus.Failed, null, null,
            [new KundaliReportFailure(string.Empty, code)], clock, token);

    /// <summary>
    /// Reads every selected section as the requesting principal and lays it out as report chapters. Sequential on
    /// purpose: the section reads share this request's scoped persistence context, which is not safe for concurrent use.
    /// </summary>
    /// <remarks>Each read is guarded on its own: a part that cannot be read is left out and the rest of its section is
    /// still printed. A section with nothing readable is recorded with no content - the report then states it as
    /// <c>section-empty</c> and prints a "no content" sentence - rather than failing the whole document.</remarks>
    private async Task<KundaliReportRenderContext> ReadReportContextAsync(ClaimsPrincipal user, KundaliReport report,
        CancellationToken token)
    {
        var display = await ReadOwnedDisplayAsync(user, report.ProfileId, token);
        var sections = new Dictionary<string, KundaliReportSectionContent>(StringComparer.Ordinal);
        foreach (var section in report.Sections)
        {
            var chapters = (await ReadReportChaptersAsync(user, report.ProfileId, section, token))
                .OfType<KundaliReportChapter>().Where(chapter => chapter.HasContent).ToArray();
            sections[section] = new KundaliReportSectionContent(section, []) { Chapters = chapters };
        }

        return new KundaliReportRenderContext(report.ReportId, display.Name, sections);
    }

    /// <summary>The chapters one section contributes, from the same reads the Kundali pages are served by.</summary>
    private async Task<IEnumerable<KundaliReportChapter?>> ReadReportChaptersAsync(ClaimsPrincipal user,
        Guid profileId, string section, CancellationToken token)
    {
        switch (section)
        {
            case KundaliSections.Overview:
                return KundaliReportComposer.Overview(
                    await TryReadAsync(() => GetOverviewAsync(user, profileId, token), token),
                    await TryReadAsync(() => details.GetBasicDetailsAsync(user, profileId, token), token),
                    await TryReadAsync(() => details.GetAvakhadaAsync(user, profileId, token), token));

            case KundaliSections.Charts:
                var main = new List<KundaliChartsSection>();
                foreach (var divisional in new[] { 1, 9 })
                {
                    if (await TryReadAsync(() => GetChartsAsync(user, profileId, divisional, token), token) is { } chart)
                        main.Add(chart);
                }

                return
                [
                    KundaliReportComposer.MainCharts(main),
                    KundaliReportComposer.Divisional(
                        await TryReadAsync(() => GetVargasAsync(user, profileId, token), token)),
                    KundaliReportComposer.Bhavas(
                        await TryReadAsync(() => GetBhavasAsync(user, profileId, token), token)),
                    KundaliReportComposer.Kp(await TryReadAsync(() => systems.GetKpAsync(user, profileId, token), token)),
                    KundaliReportComposer.Jaimini(
                        await TryReadAsync(() => details.GetKarakasAsync(user, profileId, null, token), token),
                        await TryReadAsync(() => systems.GetJaiminiAsync(user, profileId, null, token), token),
                        await TryReadAsync(() => systems.GetUpagrahasAsync(user, profileId, token), token)),
                ];

            case KundaliSections.Planets:
                return
                [
                    KundaliReportComposer.Planets(
                        await TryReadAsync(() => GetPlanetsAsync(user, profileId, token), token)),
                    KundaliReportComposer.Friendship(
                        await TryReadAsync(() => details.GetFriendshipAsync(user, profileId, token), token)),
                    KundaliReportComposer.Avasthas(
                        await TryReadAsync(() => details.GetAvasthasAsync(user, profileId, token), token)),
                ];

            case KundaliSections.Dashas:
                // The account's saved dasha system, as on the Kundali page.
                var timeline = await TryReadAsync(
                    () => GetDashasAsync(user, profileId, null, null, token), token);
                var antardashas = new List<KundaliDashaPeriods>();
                for (var index = 0; index < (timeline?.Mahadashas.Count ?? 0); index++)
                {
                    var path = new[] { index };
                    if (await TryReadAsync(() => GetDashaPeriodsAsync(user, profileId, timeline!.System, path, token),
                            token) is { } periods)
                        antardashas.Add(periods);
                }

                return [KundaliReportComposer.Dashas(timeline, antardashas)];

            case KundaliSections.Yogas:
                return
                [
                    KundaliReportComposer.Yogas(
                        await TryReadAsync(() => GetYogasAsync(user, profileId, token), token),
                        await TryReadAsync(() => GetRemediesAsync(user, profileId, token), token)),
                ];

            case KundaliSections.Ashtakavarga:
                return
                [
                    KundaliReportComposer.Ashtakavarga(
                        await TryReadAsync(() => GetAshtakavargaAsync(user, profileId, token), token)),
                ];

            case KundaliSections.Bala:
                return KundaliReportComposer.Bala(await TryReadAsync(() => GetBalaAsync(user, profileId, token), token));

            case KundaliSections.Transits:
                return
                [
                    KundaliReportComposer.Transits(
                        await TryReadAsync(() => GetGocharAsync(user, profileId, null, token), token),
                        await TryReadAsync(() => GetTransitsAsync(user, profileId, null, null, token), token)),
                ];

            case KundaliSections.Interpretations:
                return [InterpretationsChapter(
                    await TryReadAsync(() => ReadInterpretationsForReportAsync(user, profileId, token), token))];

            default:
                return [];
        }
    }

    /// <summary>
    /// One read for the report. A failure is kept to this part: it is not rethrown, so one unreadable part does not
    /// cost the reader the rest of the document, and the part is simply absent from it.
    /// </summary>
    private static async Task<T?> TryReadAsync<T>(Func<Task<T>> read, CancellationToken token) where T : class
    {
        try
        {
            return await read();
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception)
        {
            return null;
        }
    }

    /// <summary>The written readings by domain, or one sentence when none could be written.</summary>
    private static KundaliReportChapter? InterpretationsChapter(IReadOnlyList<KundaliInterpretationEntry>? entries)
    {
        if (entries is null) return null;
        var written = entries.Where(entry => !string.IsNullOrWhiteSpace(entry.Text)).ToArray();
        if (written.Length == 0)
            return new KundaliReportChapter("Interpretations",
                [new KundaliReportParagraph("Written interpretations are not available for this report yet.")]);

        var blocks = new List<KundaliReportBlock>();
        foreach (var entry in written)
        {
            blocks.Add(new KundaliReportSubheading(KundaliReportComposer.Humanize(entry.Domain)));
            blocks.Add(new KundaliReportParagraph(entry.Text!));
        }

        return new KundaliReportChapter("Interpretations", blocks);
    }

    /// <summary>One entry per domain, each narrated (or refused with its reason) as the domain route would answer.</summary>
    private async Task<IReadOnlyList<KundaliInterpretationEntry>> ReadInterpretationsForReportAsync(
        ClaimsPrincipal user, Guid profileId, CancellationToken token)
    {
        var entries = new List<KundaliInterpretationEntry>(KundaliInterpretationDomains.All.Count);
        foreach (var domain in KundaliInterpretationDomains.All)
        {
            var section = await GetInterpretationsAsync(user, profileId, domain, token);
            entries.AddRange(section.Sections.Where(entry => entry.Domain == domain));
        }

        return entries;
    }

    /// <summary>A ready report with a document gets a fresh lease; anything else is returned without one.</summary>
    private KundaliReport WithDownloadLease(KundaliReport report) =>
        report is { Status: KundaliReportStatus.Ready, DownloadUrl: not null }
            ? report with
            {
                // Whole seconds, so the expiry survives a round trip through the download link unchanged.
                DownloadExpiresAtUtc = KundaliReportDownloadLease.EffectiveExpiry(
                    DateTimeOffset.FromUnixTimeSeconds(clock.GetUtcNow().ToUnixTimeSeconds()), ReportLifetime)
            }
            : report with { DownloadExpiresAtUtc = null };

    /// <summary>Attachment name from the variant and revision only: no profile name, no ids.</summary>
    private static string DownloadFileName(KundaliReport report) =>
        string.Create(CultureInfo.InvariantCulture, $"kundali-report-{report.Variant}-r{report.Revision}.pdf");
}
