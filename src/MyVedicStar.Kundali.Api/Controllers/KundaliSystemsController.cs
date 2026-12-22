using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using MyVedicStar.API.Contracts;
using MyVedicStar.ApiProtection.Auth;
using MyVedicStar.ApiProtection.RateLimiting;
using MyVedicStar.Kundali.Business;

namespace MyVedicStar.API.Controllers;

/// <summary>Kundali alternative-system endpoints (KP, Jaimini, upagrahas). Request parsing and response shaping only; ownership and
/// validation live in the business facade. A foreign profile id is a 404, never a 403.</summary>
[ApiController, Authorize(Policy = AuthPolicyNames.ApiScope), Route("api/v1/kundali")]
[EnableRateLimiting(RateLimitPolicyNames.AuthenticatedStandard)]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
[Produces("application/json")]
[ProducesResponseType<ProblemDetails>(400), ProducesResponseType<ProblemDetails>(401), ProducesResponseType<ProblemDetails>(404), ProducesResponseType<ProblemDetails>(503)]
public sealed class KundaliSystemsController(IKundaliSystemsFacade facade) : ControllerBase
{
    /// <summary>
    /// The natal KP chart: the nine grahas and twelve Placidus cusps under the Krishnamurti ayanamsa, each with its
    /// sign, star, sub and sub-sub lord, the bhava each graha occupies, and the four-level significators by house and
    /// by planet. Withheld (with a reason) when the birth time is not exact or the ascendant is not published.
    /// </summary>
    [HttpGet("{profileId:guid}/sections/kp"), ProducesResponseType<KundaliKpResponse>(200)]
    public async Task<ActionResult<KundaliKpResponse>> Kp(Guid profileId, CancellationToken token) =>
        Ok(KundaliKpResponse.From(await facade.GetKpAsync(User, profileId, token)));

    /// <summary>
    /// KP ruling planets for a moment and place the caller chooses: the sign, star and sub lords of the rising degree
    /// and of the Moon, and the lord of the (sunrise-to-sunrise) weekday. <c>at</c> defaults to server now and is
    /// echoed. Coordinates out of range or an unknown <c>tz</c> are a 400. The ascendant part is withheld at latitudes
    /// outside the validated band, and named in <c>unsupported</c>.
    /// </summary>
    [HttpGet("kp/ruling-planets"), ProducesResponseType<KundaliKpRulingPlanetsResponse>(200)]
    public async Task<ActionResult<KundaliKpRulingPlanetsResponse>> RulingPlanets([FromQuery] decimal latitude,
        [FromQuery] decimal longitude, [FromQuery] string tz, [FromQuery] DateTimeOffset? at,
        CancellationToken token) =>
        Ok(KundaliKpRulingPlanetsResponse.From(
            await facade.GetKpRulingPlanetsAsync(User, at, latitude, longitude, tz, token)));

    /// <summary>
    /// Jaimini: the Atmakaraka under <c>scheme</c> (<c>bphs-7</c> default or <c>bphs-8</c>, the Karakas section's
    /// codes, so the two agree), the Karakamsa (navamsa sign of the Atmakaraka), the Karakamsa chart (Rashi
    /// placements with the Karakamsa as first house), the Swamsa chart (Navamsa placements, same first house) and the
    /// Arudha padas A1-A12 (A12 = Upapada) with BPHS 29 exceptions, plus their chart. Withheld with a reason when the
    /// birth time is not exact or the ascendant or a graha is withheld.
    /// </summary>
    [HttpGet("{profileId:guid}/sections/jaimini"), ProducesResponseType<KundaliJaiminiResponse>(200),
     ProducesResponseType<ProblemDetails>(400)]
    public async Task<ActionResult<KundaliJaiminiResponse>> Jaimini(Guid profileId, [FromQuery] string? scheme,
        CancellationToken token) =>
        Ok(KundaliJaiminiResponse.From(await facade.GetJaiminiAsync(User, profileId, scheme, token)));

    /// <summary>
    /// Upagrahas: Dhuma, Vyatipata, Parivesha, Indrachapa and Upaketu (BPHS 3.61-65, from the Sun) and Gulika and Mandi
    /// (from the birth day's frame), each with sign, longitude, nakshatra and pada, and a Rashi chart placing them beside
    /// the grahas. Gulika/Mandi are withheld with <c>timeBasedReason</c> when they cannot be cast.
    /// </summary>
    [HttpGet("{profileId:guid}/sections/upagrahas"), ProducesResponseType<KundaliUpagrahasResponse>(200)]
    public async Task<ActionResult<KundaliUpagrahasResponse>> Upagrahas(Guid profileId, CancellationToken token) =>
        Ok(KundaliUpagrahasResponse.From(await facade.GetUpagrahasAsync(User, profileId, token)));
}
