using System.Globalization;
using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Extensions.Logging;
using MyVedicStar.API.Contracts;
using MyVedicStar.ApiProtection.Auth;
using MyVedicStar.ApiProtection.RateLimiting;
using MyVedicStar.Kundali.Business;
using MyVedicStar.Shared.Exceptions;

namespace MyVedicStar.API.Controllers;

/// <summary>Reads several Kundali sections in one request, so opening the page does not need a request per section.
/// Request parsing and response shaping only; every section keeps its own ownership check in the Business layer.</summary>
/// <remarks>One request does the work of many, so it has the stricter limit for expensive calculations.</remarks>
[ApiController, Authorize(Policy = AuthPolicyNames.ApiScope), Route("api/v1/kundali")]
[EnableRateLimiting(RateLimitPolicyNames.AstrologyExpensive)]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
[Produces("application/json")]
[ProducesResponseType<ProblemDetails>(400), ProducesResponseType<ProblemDetails>(401), ProducesResponseType<ProblemDetails>(403), ProducesResponseType<ProblemDetails>(404)]
public sealed partial class KundaliSectionBundleController(IKundaliPageReads reads,
    ILogger<KundaliSectionBundleController> logger) : ControllerBase
{
    /// <summary>The most sections one request may name, so one request stays a bounded amount of work.</summary>
    public const int MaximumSections = 20;

    private delegate Task<object> SectionRead(IKundaliPageReads reads, ClaimsPrincipal user, Guid profileId,
        string? option, CancellationToken token);

    private sealed record Section(SectionRead Read, bool TakesOption = false);

    // Interpretations are left out: they may wait for a language model and would hold up every other section.
    private static readonly Dictionary<string, Section> Known = new(StringComparer.Ordinal)
    {
        ["overview"] = new(async (r, u, p, _, t) => KundaliOverviewResponse.From(await r.SavingSections.GetOverviewAsync(u, p, t))),
        ["planets"] = new(async (r, u, p, _, t) => KundaliPlanetsSectionResponse.From(await r.Sections.GetPlanetsAsync(u, p, t))),
        ["charts"] = new(async (r, u, p, o, t) => KundaliChartsSectionResponse.From(await r.Sections.GetChartsAsync(u, p, Division(o), t)), true),
        ["vargas"] = new(async (r, u, p, _, t) => KundaliVargasResponse.From(await r.Sections.GetVargasAsync(u, p, t))),
        ["bhavas"] = new(async (r, u, p, _, t) => KundaliBhavasResponse.From(await r.Sections.GetBhavasAsync(u, p, t))),
        ["dashas"] = new(async (r, u, p, o, t) => KundaliDashaTimelineResponse.From(await r.Sections.GetDashasAsync(u, p, o, null, t)), true),
        ["ashtakavarga"] = new(async (r, u, p, _, t) => KundaliAshtakavargaResponse.From(await r.Sections.GetAshtakavargaAsync(u, p, t))),
        ["bala"] = new(async (r, u, p, _, t) => KundaliBalaResponse.From(await r.Sections.GetBalaAsync(u, p, t))),
        ["yogas"] = new(async (r, u, p, _, t) => KundaliYogasResponse.From(await r.Sections.GetYogasAsync(u, p, t))),
        ["remedies"] = new(async (r, u, p, _, t) => KundaliRemediesResponse.From(await r.Sections.GetRemediesAsync(u, p, t))),
        ["transits"] = new(async (r, u, p, _, t) => KundaliTransitsSectionResponse.From(await r.Sections.GetTransitsAsync(u, p, null, null, t))),
        ["gochar"] = new(async (r, u, p, _, t) => KundaliGocharResponse.From(await r.Sections.GetGocharAsync(u, p, null, t))),
        ["varshaphal"] = new(async (r, u, p, _, t) => KundaliVarshaphalResponse.From(await r.SavingSections.GetVarshaphalAsync(u, p, null, t))),
        ["basic-details"] = new(async (r, u, p, _, t) => KundaliBasicDetailsResponse.From(await r.Details.GetBasicDetailsAsync(u, p, t))),
        ["avakhada"] = new(async (r, u, p, _, t) => KundaliAvakhadaResponse.From(await r.Details.GetAvakhadaAsync(u, p, t))),
        ["friendship"] = new(async (r, u, p, _, t) => KundaliFriendshipResponse.From(await r.Details.GetFriendshipAsync(u, p, t))),
        ["karakas"] = new(async (r, u, p, o, t) => KundaliKarakasResponse.From(await r.Details.GetKarakasAsync(u, p, o, t)), true),
        ["avasthas"] = new(async (r, u, p, _, t) => KundaliAvasthasResponse.From(await r.Details.GetAvasthasAsync(u, p, t))),
        ["kp"] = new(async (r, u, p, _, t) => KundaliKpResponse.From(await r.Systems.GetKpAsync(u, p, t))),
        ["jaimini"] = new(async (r, u, p, o, t) => KundaliJaiminiResponse.From(await r.Systems.GetJaiminiAsync(u, p, o, t)), true),
        ["upagrahas"] = new(async (r, u, p, _, t) => KundaliUpagrahasResponse.From(await r.Systems.GetUpagrahasAsync(u, p, t))),
    };

    /// <summary>Several sections of one owned profile. <c>include</c> names them, separated by commas, as in
    /// <c>?include=planets,charts:9</c>. After a colon, <c>charts</c> takes the division, <c>dashas</c> the
    /// system, and <c>karakas</c> and <c>jaimini</c> the scheme; without it each uses its own route's default. Sections
    /// that depend on the time describe server now.</summary>
    /// <remarks>An unknown name or option, or more than 20 names, is a 400. A foreign profile id is a 404. Any
    /// other failure affects only its own section, which is then named in <c>failed</c>.</remarks>
    [HttpGet("{profileId:guid}/sections"), ProducesResponseType<KundaliSectionBundleResponse>(200)]
    public async Task<ActionResult<KundaliSectionBundleResponse>> Sections(Guid profileId,
        [FromQuery] string? include, CancellationToken token)
    {
        var requested = (include ?? string.Empty)
            .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Distinct(StringComparer.Ordinal).ToArray();
        if (requested.Length is 0 or > MaximumSections)
            throw new ValidationException($"Name 1 to {MaximumSections} sections with 'include'.");
        var work = requested.Select(name => (Name: name, Parsed: Parse(name))).ToArray();

        var sections = new Dictionary<string, object>(StringComparer.Ordinal);
        var failed = new List<string>();
        // One after another: the sections share the request's database connection.
        foreach (var (name, (section, option)) in work)
        {
            try
            {
                sections[name] = await section.Read(reads, User, profileId, option, token);
            }
            catch (Exception exception) when (!token.IsCancellationRequested && !RefusesRequest(exception, option))
            {
                LogSectionFailed(logger, name, exception.GetType().Name);
                failed.Add(name);
            }
        }

        return Ok(new KundaliSectionBundleResponse(sections, failed));
    }

    private static (Section Section, string? Option) Parse(string name)
    {
        var parts = name.Split(':', 2);
        if (!Known.TryGetValue(parts[0], out var section) || (parts.Length == 2 && (!section.TakesOption || parts[1].Length == 0)))
            throw new ValidationException("'include' names an unknown Kundali section.");
        var option = parts.Length == 2 ? parts[1] : null;
        if (parts[0] == "charts") Division(option);
        return (section, option);
    }

    private static int Division(string? option)
    {
        if (option is null) return 1;
        return int.TryParse(option, NumberStyles.None, CultureInfo.InvariantCulture, out var division) && division > 0
            ? division
            : throw new ValidationException("A chart division must be a positive whole number.");
    }

    // These are about the caller, the profile or the option in the request. A section that refuses the birth details
    // themselves, like varshaphal for a birth over 150 years ago, fails alone.
    private static bool RefusesRequest(Exception exception, string? option) =>
        exception is AuthenticationFailedException or AccountInactiveException or ResourceNotFoundException
        || (exception is ValidationException && option is not null);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Kundali section {Section} failed in a combined read ({ErrorType}); the caller reads it separately")]
    private static partial void LogSectionFailed(ILogger logger, string section, string errorType);
}
