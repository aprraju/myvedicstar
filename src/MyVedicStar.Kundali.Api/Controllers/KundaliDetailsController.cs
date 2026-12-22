using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using MyVedicStar.API.Contracts;
using MyVedicStar.ApiProtection.Auth;
using MyVedicStar.ApiProtection.RateLimiting;
using MyVedicStar.Kundali.Business;

namespace MyVedicStar.API.Controllers;

/// <summary>Kundali chart-details sections: basic details, Avakhada, planetary friendship, Jaimini karakas and
/// avasthas. Each is its own endpoint so the page renders them independently. Request parsing and response shaping
/// only; ownership and validation live in the Business facade. A foreign profile id returns 404.</summary>
[ApiController, Authorize(Policy = AuthPolicyNames.ApiScope), Route("api/v1/kundali")]
[EnableRateLimiting(RateLimitPolicyNames.AuthenticatedStandard)]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
[Produces("application/json")]
[ProducesResponseType<ProblemDetails>(401), ProducesResponseType<ProblemDetails>(403), ProducesResponseType<ProblemDetails>(404), ProducesResponseType<ProblemDetails>(503)]
public sealed class KundaliDetailsController(IKundaliDetailsFacade facade) : ControllerBase
{
    /// <summary>Birth data (date, time, weekday, place, coordinates, zone, local mean time and its correction, UTC), the
    /// Panchang at birth (tithi, paksha, yoga, karana, vara, sunrise, sunset, day length, Ishtkaal) and the
    /// astronomical constants (ayanamsa, Julian day, obliquity, local sidereal time).</summary>
    [HttpGet("{profileId:guid}/sections/basic-details"), ProducesResponseType<KundaliBasicDetailsResponse>(200)]
    public async Task<ActionResult<KundaliBasicDetailsResponse>> BasicDetails(Guid profileId, CancellationToken token) =>
        Ok(KundaliBasicDetailsResponse.From(await facade.GetBasicDetailsAsync(User, profileId, token)));

    /// <summary>The Avakhada chakra (varna, vashya, yoni, gana, nadi, tatva, signs and nakshatra). Attributes without a
    /// cited table, and the favourable points and Ghatak tables, are named in <c>unsupported</c>.</summary>
    [HttpGet("{profileId:guid}/sections/avakhada"), ProducesResponseType<KundaliAvakhadaResponse>(200)]
    public async Task<ActionResult<KundaliAvakhadaResponse>> Avakhada(Guid profileId, CancellationToken token) =>
        Ok(KundaliAvakhadaResponse.From(await facade.GetAvakhadaAsync(User, profileId, token)));

    /// <summary>Natural, temporal and five-fold friendship among the seven grahas (BPHS 3.55-58).</summary>
    [HttpGet("{profileId:guid}/sections/friendship"), ProducesResponseType<KundaliFriendshipResponse>(200)]
    public async Task<ActionResult<KundaliFriendshipResponse>> Friendship(Guid profileId, CancellationToken token) =>
        Ok(KundaliFriendshipResponse.From(await facade.GetFriendshipAsync(User, profileId, token)));

    /// <summary>Jaimini Chara karakas and the Sthira karakas (BPHS 32). <c>scheme</c> is <c>bphs-7</c> (default) or
    /// <c>bphs-8</c> (Rahu included); any other value is a 400.</summary>
    [HttpGet("{profileId:guid}/sections/karakas"), ProducesResponseType<KundaliKarakasResponse>(200),
     ProducesResponseType<ProblemDetails>(400)]
    public async Task<ActionResult<KundaliKarakasResponse>> Karakas(Guid profileId, [FromQuery] string? scheme,
        CancellationToken token) =>
        Ok(KundaliKarakasResponse.From(await facade.GetKarakasAsync(User, profileId, scheme, token)));

    /// <summary>Baladi, Jagradadi and Deeptadi avasthas of the seven grahas (BPHS 45).</summary>
    [HttpGet("{profileId:guid}/sections/avasthas"), ProducesResponseType<KundaliAvasthasResponse>(200)]
    public async Task<ActionResult<KundaliAvasthasResponse>> Avasthas(Guid profileId, CancellationToken token) =>
        Ok(KundaliAvasthasResponse.From(await facade.GetAvasthasAsync(User, profileId, token)));
}
