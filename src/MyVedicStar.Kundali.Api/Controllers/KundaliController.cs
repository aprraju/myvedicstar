using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using MyVedicStar.API.Contracts;
using MyVedicStar.ApiProtection.Auth;
using MyVedicStar.ApiProtection.RateLimiting;
using MyVedicStar.Kundali.Business;

namespace MyVedicStar.API.Controllers;

/// <summary>Kundali module endpoints. No business rules live here: request parsing and response shaping only, with
/// ownership, idempotency and capability checks enforced in the Business layer. The owner is always the authenticated
/// principal, so a foreign profile id returns 404 and never a 403 with detail.</summary>
[ApiController, Authorize(Policy = AuthPolicyNames.ApiScope), Route("api/v1/kundali")]
[EnableRateLimiting(RateLimitPolicyNames.AuthenticatedStandard)]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
[Produces("application/json")]
[ProducesResponseType<ProblemDetails>(400), ProducesResponseType<ProblemDetails>(401), ProducesResponseType<ProblemDetails>(403), ProducesResponseType<ProblemDetails>(404), ProducesResponseType<ProblemDetails>(409), ProducesResponseType<ProblemDetails>(503)]
public sealed class KundaliController(IKundaliFacade facade) : ControllerBase
{
    /// <summary>The published supported/unsupported capability boundary. Account-independent reference data.</summary>
    [HttpGet("capabilities"), ProducesResponseType<KundaliCapabilitiesResponse>(200)]
    public ActionResult<KundaliCapabilitiesResponse> Capabilities() =>
        Ok(KundaliCapabilitiesResponse.From(facade.GetCapabilities()));

    /// <summary>Reads the aggregate and current revision for an owned profile. A profile with no Kundali yet returns
    /// 200 with <c>hasResult: false</c>, which the shell renders as "not generated yet".</summary>
    [HttpGet("{profileId:guid}"), RevisionCacheHeaders, ProducesResponseType<KundaliViewResponse>(200), ProducesResponseType(304)]
    public async Task<ActionResult<KundaliViewResponse>> Get(Guid profileId, CancellationToken token) =>
        Ok(KundaliViewResponse.From(await facade.GetAsync(User, profileId, token)));

    /// <summary>KUN-05 overview slice: birth details, calculation conventions and whichever astrological blocks can
    /// currently be produced. Blocks that cannot be computed are omitted and reported in <c>unsupported</c> with a
    /// reason code, so a missing engine is never presented as birth-time uncertainty. A foreign or unknown profile id
    /// returns 404 - never 403 with detail.</summary>
    [HttpGet("{profileId:guid}/overview"), RevisionCacheHeaders, ProducesResponseType<KundaliOverviewResponse>(200), ProducesResponseType(304)]
    public async Task<ActionResult<KundaliOverviewResponse>> Overview(Guid profileId, CancellationToken token) =>
        Ok(KundaliOverviewResponse.From(await facade.GetOverviewAsync(User, profileId, token)));


    /// <summary>KUN-09 dasha timeline. <c>at</c> selects the instant the period path describes; omitting it means
    /// server now, and the resolved instant is echoed in the response so the caller never has to assume it.
    /// A <c>system</c> that does not exist is a 400, never a silent fallback to another system's dates. A system that exists but is not yet validated is answered with a reason code.</summary>
    [HttpGet("{profileId:guid}/sections/dashas"), ProducesResponseType<KundaliDashaTimelineResponse>(200)]
    public async Task<ActionResult<KundaliDashaTimelineResponse>> Dashas(Guid profileId,
        [FromQuery] string? system, [FromQuery] DateTimeOffset? at, CancellationToken token) =>
        Ok(KundaliDashaTimelineResponse.From(
            await facade.GetDashasAsync(User, profileId, system, at, token)));

    /// <summary>Dasha drill-down, loaded one level at a time so each response stays small. <c>path</c> is the
    /// dot-separated zero-based indices of the period to open (e.g. <c>2.5</c> = the 6th antardasha of the 3rd
    /// mahadasha); omitted or empty lists the top level. Vimshottari opens to four levels (sookshma), Yogini and Chara
    /// to two. A malformed or too-deep path, or an unknown system, is a 400.</summary>
    [HttpGet("{profileId:guid}/sections/dashas/periods"), ProducesResponseType<KundaliDashaPeriodsResponse>(200),
     ProducesResponseType(400)]
    public async Task<ActionResult<KundaliDashaPeriodsResponse>> DashaPeriods(Guid profileId,
        [FromQuery] string? system, [FromQuery] string? path, CancellationToken token) =>
        Ok(KundaliDashaPeriodsResponse.From(
            await facade.GetDashaPeriodsAsync(User, profileId, system, ParseDashaPath(path), token)));

    /// <summary>Parses "2.5.1" into indices. At most four segments of at most three digits each; anything else is a
    /// validation error rather than a guess.</summary>
    private static int[] ParseDashaPath(string? path)
    {
        if (string.IsNullOrWhiteSpace(path))
            return [];
        var segments = path.Split('.');
        if (segments.Length > 4 || segments.Any(segment => segment.Length is 0 or > 3 || !segment.All(char.IsAsciiDigit)))
            throw new MyVedicStar.Shared.Exceptions.ValidationException(MyVedicStar.Kundali.Shared.KundaliErrors.InvalidDashaPath);
        return segments.Select(segment => int.Parse(segment, System.Globalization.CultureInfo.InvariantCulture)).ToArray();
    }



    /// <summary>
    /// KUN-15: compares two owned profiles with Ashtakoota. Deliberately OUTSIDE the `sections` family: a comparison
    /// is about a pair, not about one profile's section, and nesting it under a profile id would imply the result
    /// belongs to whichever profile happened to be named first.
    /// </summary>
    /// <remarks>
    /// <para><b>Scores only, no verdict.</b> The response reports each koota, the total and a certainty. It carries no
    /// pass/fail field because the minimum acceptable-match threshold is an owner decision that is still open; nothing
    /// here invents one to fill the gap.</para>
    /// <para>Same profile twice is a 400. A profile the caller does not own is a 404, identical to a missing one, so
    /// this endpoint cannot be used to probe for another account's profiles.</para>
    /// </remarks>
    [HttpGet("comparisons/{profileA:guid}/{profileB:guid}"), EnableRateLimiting(KundaliRateLimitPolicies.Heavy), ProducesResponseType<KundaliAshtakootaComparisonResponse>(200)]
    /// <param name="bride">Which of the two profiles is the bride; Varna and Vashya are scored bride-to-groom and are
    /// reported unscored without it. A value naming neither profile is a 400.</param>
    public async Task<ActionResult<KundaliAshtakootaComparisonResponse>> Compare(Guid profileA, Guid profileB,
        [FromQuery] Guid? bride, CancellationToken token) =>
        Ok(KundaliAshtakootaComparisonResponse.From(
            await facade.CompareAsync(User, profileA, profileB, bride, token)));

    /// <summary>KUN-07 divisional chart. Only the divisions whose mapping rule is implemented are served; an unknown
    /// one is a 400 rather than a nearest-approximation. Placements cover the bodies the engine can produce - sun and
    /// moon - and the rest are absent with a precision status that says so, never silently blank.</summary>
    [HttpGet("{profileId:guid}/sections/charts"), ProducesResponseType<KundaliChartsSectionResponse>(200)]
    public async Task<ActionResult<KundaliChartsSectionResponse>> Charts(Guid profileId,
        [FromQuery] int divisional, CancellationToken token) =>
        Ok(KundaliChartsSectionResponse.From(
            await facade.GetChartsAsync(User, profileId, divisional == 0 ? 1 : divisional, token)));



    /// <summary>Shodashvarga: the sixteen vargas from one engine run, each in the single-chart shape with its
    /// own precision - D60 is provisional on its own entry (ADR-0016), the others are unaffected.</summary>
    [HttpGet("{profileId:guid}/sections/vargas"), ProducesResponseType<KundaliVargasResponse>(200)]
    public async Task<ActionResult<KundaliVargasResponse>> Vargas(Guid profileId, CancellationToken token) =>
        Ok(KundaliVargasResponse.From(await facade.GetVargasAsync(User, profileId, token)));

    /// <summary>Bhava Chalit: the twelve bhavas (start/sandhi, madhya, end and their signs) in the equal-from-Lagna
    /// frame Bhava Bala uses, the grahas each bhava holds, and the sphuta drishti of the seven grahas on each bhava
    /// madhya. <c>unsupported</c> with a reason when the ascendant is withheld; Rahu and Ketu are named in
    /// <c>aspects.unsupported</c>, never given a zero.</summary>
    [HttpGet("{profileId:guid}/sections/bhavas"), ProducesResponseType<KundaliBhavasResponse>(200)]
    public async Task<ActionResult<KundaliBhavasResponse>> Bhavas(Guid profileId, CancellationToken token) =>
        Ok(KundaliBhavasResponse.From(await facade.GetBhavasAsync(User, profileId, token)));

    /// <summary>KUN-08 planets section. The response separates implemented <c>rules</c> from actual <c>placements</c>:
    /// dignity and aspect rules cover all nine grahas, but a placement appears only when the engine has a position for
    /// it. Anything absent is named in <c>unsupported</c> - never an empty cell.</summary>
    [HttpGet("{profileId:guid}/sections/planets"), ProducesResponseType<KundaliPlanetsSectionResponse>(200)]
    public async Task<ActionResult<KundaliPlanetsSectionResponse>> Planets(Guid profileId, CancellationToken token) =>
        Ok(KundaliPlanetsSectionResponse.From(await facade.GetPlanetsAsync(User, profileId, token)));



    /// <summary>KUN-11 ashtakavarga. Returns bhinnashtakavarga per planet and the sarvashtakavarga aggregate. When any
    /// required reference point is unavailable the section is withheld with a reason - a partial table would look
    /// complete and be silently wrong.</summary>
    [HttpGet("{profileId:guid}/sections/ashtakavarga"), ProducesResponseType<KundaliAshtakavargaResponse>(200)]
    public async Task<ActionResult<KundaliAshtakavargaResponse>> Ashtakavarga(Guid profileId, CancellationToken token) =>
        Ok(KundaliAshtakavargaResponse.From(await facade.GetAshtakavargaAsync(User, profileId, token)));

    /// <summary>
    /// KUN-13 transit section for an explicit reference instant. <c>at</c> selects the instant the positions describe;
    /// omitting it means server now, and the resolved instant is echoed so the caller never has to assume it. An
    /// unresolvable <c>tz</c> is a 400, never a quiet substitution of the profile's zone.
    /// </summary>
    /// <summary>Gochar: all nine transiting grahas at <c>at</c> (server now when omitted) read against the natal Lagna
    /// and Moon, with the natal Ashtakavarga bindus of each transited sign, and the transit Moon's Tarabala and
    /// Chandrabala.</summary>
    [HttpGet("{profileId:guid}/sections/gochar"), EnableRateLimiting(KundaliRateLimitPolicies.Heavy), OrdinaryWithoutParameters, ProducesResponseType<KundaliGocharResponse>(200)]
    public async Task<ActionResult<KundaliGocharResponse>> Gochar(Guid profileId, [FromQuery] DateTimeOffset? at,
        CancellationToken token) =>
        Ok(KundaliGocharResponse.From(await facade.GetGocharAsync(User, profileId, at, token)));

    [HttpGet("{profileId:guid}/sections/transits"), EnableRateLimiting(KundaliRateLimitPolicies.Heavy), OrdinaryWithoutParameters, ProducesResponseType<KundaliTransitsSectionResponse>(200)]
    public async Task<ActionResult<KundaliTransitsSectionResponse>> Transits(Guid profileId,
        [FromQuery] DateTimeOffset? at, [FromQuery] string? tz, CancellationToken token) =>
        Ok(KundaliTransitsSectionResponse.From(
            await facade.GetTransitsAsync(User, profileId, at, tz, token)));

    /// <summary>
    /// KUN-13 alert consents for an owned profile. Empty subscriptions mean the reader has opted out of everything,
    /// which is the default and is reported as an empty list rather than a 404.
    /// </summary>
    [HttpGet("{profileId:guid}/alerts"), ProducesResponseType<KundaliAlertsResponse>(200)]
    public async Task<ActionResult<KundaliAlertsResponse>> Alerts(Guid profileId, CancellationToken token) =>
        Ok(KundaliAlertsResponse.From(await facade.GetAlertsAsync(User, profileId, token)));

    /// <summary>
    /// KUN-13 opt-in. Idempotent: repeating the same request leaves one consent per event type and keeps the original
    /// consent timestamp, so a retry cannot look like a new consent event. Email only, per the approved default.
    /// </summary>
    [HttpPut("{profileId:guid}/alerts"), ProducesResponseType<KundaliAlertsResponse>(200)]
    public async Task<ActionResult<KundaliAlertsResponse>> SubscribeAlerts(Guid profileId,
        KundaliAlertSubscriptionRequest request, CancellationToken token) =>
        Ok(KundaliAlertsResponse.From(await facade.GrantAlertsAsync(User, profileId, request.EventTypes,
            request.Channel, token)));

    /// <summary>KUN-13 opt-out. Removes every consent for the profile; the count is echoed so the caller can tell
    /// "revoked something" from "there was nothing to revoke".</summary>
    [HttpDelete("{profileId:guid}/alerts"), ProducesResponseType(204)]
    public async Task<IActionResult> RevokeAlerts(Guid profileId, CancellationToken token)
    {
        _ = await facade.RevokeAlertsAsync(User, profileId, token);
        return NoContent();
    }

    /// <summary>KUN-12 Shadbala and Bhava Bala. Returned as two separate top-level objects - planetary strength and house
    /// strength are different quantities and are never merged into one score.</summary>
    /// <remarks>All six Shadbala components and Bhava Bala (Adhipati, Dig, Drishti per house) are
    /// computed. <c>complete</c> is false only when this chart lacks an input - no published ascendant (Dig, Kendradi,
    /// Bhava Bala), an inexact birth time (Kala, Chesta) or a planetary war (Yuddha) - and each withheld item is named in
    /// <c>unsupported</c>; read <c>ratioToThreshold</c> against the required-rupas table only when <c>complete</c> is
    /// true. Component names are lower case (<c>sthana</c>, <c>dig</c>, ...).</remarks>
    [HttpGet("{profileId:guid}/sections/bala"), ProducesResponseType<KundaliBalaResponse>(200)]
    public async Task<ActionResult<KundaliBalaResponse>> Bala(Guid profileId, CancellationToken token) =>
        Ok(KundaliBalaResponse.From(await facade.GetBalaAsync(User, profileId, token)));

    /// <summary>KUN-10 yoga and dosha assessments: each finding's name, status and plain-language explanation.</summary>
    [HttpGet("{profileId:guid}/sections/yogas"), ProducesResponseType<KundaliYogasResponse>(200)]
    public async Task<ActionResult<KundaliYogasResponse>> Yogas(Guid profileId, CancellationToken token) =>
        Ok(KundaliYogasResponse.From(await facade.GetYogasAsync(User, profileId, token)));

    /// <summary>KUN-16 remedies (api#128). Each item is bound to the finding it addresses. Only evaluated
    /// findings carry a remedy; findings without one are not listed.</summary>
    [HttpGet("{profileId:guid}/sections/remedies"), ProducesResponseType<KundaliRemediesResponse>(200)]
    public async Task<ActionResult<KundaliRemediesResponse>> Remedies(Guid profileId, CancellationToken token) =>
        Ok(KundaliRemediesResponse.From(await facade.GetRemediesAsync(User, profileId, token)));


    /// <summary>KUN-14 evidence-based interpretations for one domain (api#54). The response enumerates every domain in
    /// the closed set with its own status and reason, so a withheld domain is visible rather than absent. An unknown
    /// domain is a 400, never a silent fallback to another one; a foreign profile id is a 404. An ABSENT domain means no
    /// filter: all five domains are returned with their own status and reason, so the plain route is well defined.</summary>
    [HttpGet("{profileId:guid}/sections/interpretations"), ProducesResponseType<KundaliInterpretationsResponse>(200)]
    public async Task<ActionResult<KundaliInterpretationsResponse>> Interpretations(Guid profileId,
        [FromQuery] string? domain, CancellationToken token) =>
        Ok(KundaliInterpretationsResponse.From(await facade.GetInterpretationsAsync(User, profileId,
            domain, token)));

    /// <summary>KUN-14 (api#210, api#320) Varshaphal for one owned profile: the annual chart cast for the sidereal solar
    /// return, or the capability gap with a reason from the closed set. <paramref name="year"/> selects the return; when
    /// omitted it is the Varsha year running now. A year at or before the birth year, or more than 150 years after it, is
    /// a 400. A foreign profile id is a 404, exactly as for the other sections, so this route is not a membership
    /// oracle.</summary>
    [HttpGet("{profileId:guid}/sections/varshaphal"), EnableRateLimiting(KundaliRateLimitPolicies.Heavy), OrdinaryWithoutParameters]
    [ProducesResponseType<KundaliVarshaphalResponse>(StatusCodes.Status200OK)]
    public async Task<ActionResult<KundaliVarshaphalResponse>> Varshaphal(Guid profileId, [FromQuery] int? year,
        CancellationToken token) =>
        Ok(KundaliVarshaphalResponse.From(await facade.GetVarshaphalAsync(User, profileId, year, token)));

    /// <summary>Starts a generation. Idempotent per profile, input snapshot and settings, so repeated clicks enqueue
    /// once. Returns 202 with the running revision.</summary>
    [HttpPost("{profileId:guid}/generations"), ResponseCache(NoStore = true, Location = ResponseCacheLocation.None),
        ProducesResponseType<KundaliViewResponse>(202)]
    public async Task<ActionResult<KundaliViewResponse>> Generate(Guid profileId, CancellationToken token) =>
        Accepted(KundaliViewResponse.From(await facade.GenerateAsync(User, profileId, token)));

    /// <summary>Retries a failed generation for the same snapshot and settings.</summary>
    [HttpPost("{profileId:guid}/retry"), ResponseCache(NoStore = true, Location = ResponseCacheLocation.None),
        ProducesResponseType<KundaliViewResponse>(202)]
    public async Task<ActionResult<KundaliViewResponse>> Retry(Guid profileId, CancellationToken token) =>
        Accepted(KundaliViewResponse.From(await facade.RetryAsync(User, profileId, token)));

    /// <summary>Display preferences. Presentation-only: saving these never changes planetary facts or recalculates.</summary>
    [HttpGet("{profileId:guid}/preferences"), ProducesResponseType<KundaliPreferencesResponse>(200)]
    public async Task<ActionResult<KundaliPreferencesResponse>> GetPreferences(Guid profileId, CancellationToken token) =>
        Ok(KundaliPreferencesResponse.From(await facade.GetPreferencesAsync(User, profileId, token)));

    [HttpPut("{profileId:guid}/preferences"), ProducesResponseType<KundaliPreferencesResponse>(200)]
    public async Task<ActionResult<KundaliPreferencesResponse>> SavePreferences(Guid profileId,
        SaveKundaliPreferencesRequest request, CancellationToken token) =>
        Ok(KundaliPreferencesResponse.From(await facade.SavePreferencesAsync(User, profileId, request.ChartStyle,
            request.Revision, token)));

    /// <summary>Requests a report (KUN-17). Returns 202 with the report in a settled state; the caller polls
    /// <c>GetReport</c> with the id from the BODY (a Location header is also sent, but a contract must not assume the
    /// client's HTTP layer exposes headers).</summary>
    /// <remarks>
    /// The declarations below are now earned: <c>RequestReportAsync</c> validates the request against two closed
    /// vocabularies (400 on a bad variant, an empty selection, an unknown section, or a section this variant does not
    /// render), proves ownership (404), and settles <c>failed</c> with a closed failure code rather than throwing. A
    /// generation failure is a 202 with <c>status: failed</c>, not a 500 - it is a fact about the report, and the
    /// caller's next action is to read why.
    /// </remarks>
    [HttpPost("{profileId:guid}/reports"), EnableRateLimiting(KundaliRateLimitPolicies.Heavy), RevisionCacheHeaders,
     ProducesResponseType<KundaliReportResponse>(StatusCodes.Status202Accepted),
     ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest, "application/problem+json"),
     ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound, "application/problem+json")]
    public async Task<ActionResult<KundaliReportResponse>> RequestReport(Guid profileId,
        KundaliReportRequestResponse request, CancellationToken token)
    {
        var report = ToResponse(await facade.RequestReportAsync(User, profileId, request.ToRequest(), token));

        return AcceptedAtAction(nameof(GetReport), new { profileId, reportId = report.ReportId }, report);
    }

    /// <summary>Reads report state and, once ready, the download URL with the instant it dies.</summary>
    /// <remarks>
    /// 200 and 404 are earned. <b>410 is deliberately NOT declared</b>: an expired download URL is refused at the
    /// download route (<see cref="DownloadReport"/>), not here - this read reports the report, and a report with an
    /// expired URL is still a readable report. Each read issues a fresh lease, so reading again is how a caller renews
    /// an expired link.
    /// </remarks>
    [HttpGet("{profileId:guid}/reports/{reportId:guid}"), RevisionCacheHeaders,
     ProducesResponseType<KundaliReportResponse>(StatusCodes.Status200OK),
     ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound, "application/problem+json")]
    public async Task<ActionResult<KundaliReportResponse>> GetReport(Guid profileId, Guid reportId,
        CancellationToken token) =>
        Ok(ToResponse(await facade.GetReportAsync(User, profileId, reportId, token)));

    /// <summary>Downloads a ready report as a PDF attachment (KUN-17). Use the <c>downloadUrl</c> from the report
    /// read; the bearer token is required as on every Kundali route.</summary>
    /// <param name="profileId">The owned profile.</param>
    /// <param name="reportId">The report.</param>
    /// <param name="expires">The lease expiry from <c>downloadUrl</c>, in Unix seconds (UTC).</param>
    /// <param name="token">Request cancellation.</param>
    /// <remarks>
    /// <para>Streamed through the API rather than redirected to storage: the storage account admits no browser traffic,
    /// and streaming keeps the ownership and lease checks on every download.</para>
    /// <list type="bullet">
    /// <item>200 <c>application/pdf</c> with <c>Content-Disposition: attachment</c> and <c>Cache-Control: private, no-store</c>.</item>
    /// <item>400 when <c>expires</c> is missing or names an expiry this server could not have issued.</item>
    /// <item>404 for a missing, foreign or not-yet-ready report - one answer, so the route is not an existence oracle.</item>
    /// <item>410 when the lease has expired; read the report again for a fresh <c>downloadUrl</c>.</item>
    /// </list>
    /// </remarks>
    [HttpGet("{profileId:guid}/reports/{reportId:guid}/download", Name = DownloadReportRoute), RevisionCacheHeaders,
     Produces(MyVedicStar.Kundali.Shared.KundaliReportDocumentFormats.PdfContentType, "application/problem+json"),
     ProducesResponseType<FileStreamResult>(StatusCodes.Status200OK, MyVedicStar.Kundali.Shared.KundaliReportDocumentFormats.PdfContentType),
     ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest, "application/problem+json"),
     ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound, "application/problem+json"),
     ProducesResponseType<ProblemDetails>(StatusCodes.Status410Gone, "application/problem+json")]
    public async Task<IActionResult> DownloadReport(Guid profileId, Guid reportId, [FromQuery] long? expires,
        CancellationToken token)
    {
        var download = await facade.DownloadReportAsync(User, profileId, reportId, LeaseExpiry(expires), token);

        // A file result is not an ObjectResult, so the revision filter does not stamp it: the no-store value is written
        // here so a proxy can never keep a copy past the lease.
        Response.Headers.CacheControl = RevisionCacheHeadersAttribute.CacheControlValue;
        if (download.IsExpired)
            return Problem(statusCode: StatusCodes.Status410Gone, title: "Gone",
                detail: "The report download link has expired. Read the report again for a fresh download link.");

        var document = download.Document!;
        return File(document.Content, document.ContentType, download.FileName, enableRangeProcessing: false);
    }

    private const string DownloadReportRoute = "KundaliReportDownload";

    /// <summary>Maps a report, publishing this API's download route (with the lease expiry) as its download URL.</summary>
    private KundaliReportResponse ToResponse(MyVedicStar.Kundali.Shared.KundaliReport report) =>
        KundaliReportResponse.From(report, ready => Url.RouteUrl(DownloadReportRoute, new
        {
            profileId = ready.ProfileId,
            reportId = ready.ReportId,
            expires = ready.DownloadExpiresAtUtc!.Value.ToUnixTimeSeconds()
        }));

    /// <summary>Unix seconds to an instant; out-of-range or absent values are treated as no lease (400 in Business).</summary>
    private static DateTimeOffset? LeaseExpiry(long? expires) =>
        expires is >= 0 and <= 253402300799 ? DateTimeOffset.FromUnixTimeSeconds(expires.Value) : null;
}