using System.Security.Claims;
using MyVedicStar.Kundali.Shared;
using MyVedicStar.Shared.Exceptions;
using MyVedicStar.VedicProfiles.Shared;

namespace MyVedicStar.Kundali.Business;

/// <summary>
/// The Kundali's alternative systems - KP today - as a business entry point of their own, so the main facade does not
/// grow a method per system. Same ownership rules: a foreign or unknown profile is a 404, never a 403.
/// </summary>
public interface IKundaliSystemsFacade
{
    /// <summary>The natal KP chart: planets and Placidus cusps with their four lords, and the significators.</summary>
    Task<KundaliKpSection> GetKpAsync(ClaimsPrincipal user, Guid profileId, CancellationToken token);

    /// <summary>KP ruling planets at <paramref name="at"/> (server now when null) for a place the caller chooses.</summary>
    Task<KundaliKpRulingPlanets> GetKpRulingPlanetsAsync(ClaimsPrincipal user, DateTimeOffset? at, decimal latitude,
        decimal longitude, string timezoneId, CancellationToken token);

    /// <summary>Jaimini: Chara karakas, Karakamsa and Swamsa charts, Arudha padas.</summary>
    /// <remarks><paramref name="karakaScheme"/> is a Karakas-section scheme code (null = its default); the Atmakaraka
    /// behind the Karakamsa is taken under it, so the two sections always agree. An unknown code is a validation
    /// error.</remarks>
    Task<KundaliJaiminiSection> GetJaiminiAsync(ClaimsPrincipal user, Guid profileId, string? karakaScheme,
        CancellationToken token);

    /// <summary>The Sun-based upagrahas and Gulika/Mandi, with a chart placing them.</summary>
    Task<KundaliUpagrahasSection> GetUpagrahasAsync(ClaimsPrincipal user, Guid profileId, CancellationToken token);
}

internal sealed class KundaliSystemsFacade(IKundaliProfileReader profiles, IKundaliAstronomyMetadataReader metadataReader,
    IKundaliCalculationEngine calculationEngine, IKundaliKpRules kpRules, IKundaliSpecialPointsRules specialPoints,
    TimeProvider clock) : IKundaliSystemsFacade
{
    /// <summary>The nine grahas a KP chart places. A chart missing one would mis-state every significator list.</summary>
    private static readonly string[] NineGrahas =
        ["Sun", "Moon", "Mars", "Mercury", "Jupiter", "Venus", "Saturn", "Rahu", "Ketu"];

    public async Task<KundaliKpSection> GetKpAsync(ClaimsPrincipal user, Guid profileId, CancellationToken token)
    {
        var (input, engine) = await CalculateAsync(user, profileId, token);

        var published = (engine.GrahaPositions ?? [])
            .Where(graha => graha.SiderealLongitude.HasValue)
            .ToArray();
        var reason = input.BirthTimeMode switch
        {
            BirthTimeMode.Unknown => KundaliUnsupportedReasons.BirthTimeUnknown,
            BirthTimeMode.Approximate => KundaliUnsupportedReasons.BirthTimeApproximate,
            _ => engine.SiderealAscendantLongitude is null
              || NineGrahas.Any(name => published.All(graha => graha.Graha != name))
                ? KundaliUnsupportedReasons.UnvalidatedReference
                : null,
        };

        return reason is null ? kpRules.Cast(input, published) : Withheld(reason);
    }

    public async Task<KundaliKpRulingPlanets> GetKpRulingPlanetsAsync(ClaimsPrincipal user, DateTimeOffset? at,
        decimal latitude, decimal longitude, string timezoneId, CancellationToken token)
    {
        // Account-independent astronomy, but still a signed-in feature: the caller must be a registered account.
        _ = await profiles.GetRegisteredAccountIdAsync(user, token);

        if (latitude is < -90m or > 90m || longitude is < -180m or > 180m)
            throw new ValidationException(KundaliErrors.InvalidCoordinates);
        if (!ZoneIsResolvable(timezoneId))
            throw new ValidationException(KundaliErrors.InvalidTimezone);

        return kpRules.RulingPlanets(at ?? clock.GetUtcNow(), latitude, longitude, timezoneId);
    }

    public async Task<KundaliJaiminiSection> GetJaiminiAsync(ClaimsPrincipal user, Guid profileId,
        string? karakaScheme, CancellationToken token)
    {
        var schemes = specialPoints.KarakaSchemes;
        var scheme = string.IsNullOrWhiteSpace(karakaScheme) ? schemes[0] : karakaScheme.Trim().ToLowerInvariant();
        if (!schemes.Contains(scheme, StringComparer.Ordinal))
            throw new ValidationException(
                $"Unknown karaka scheme. Supported values are {string.Join(", ", schemes)}.");

        var (input, engine) = await CalculateAsync(user, profileId, token);
        var published = Published(engine);

        // Karakas need all seven grahas, Arudhas the Lagna and every sign lord (Rahu and Ketu for the dual signs):
        // nothing is published from a partial chart.
        var reason = TimeReason(input.BirthTimeMode)
                     ?? (engine.SiderealAscendantLongitude is null || !HasAllNine(published)
                         ? KundaliUnsupportedReasons.UnvalidatedReference
                         : null);
        return reason is null
            ? specialPoints.Jaimini(published, engine.SiderealAscendantLongitude!.Value, scheme)
            : new KundaliJaiminiSection(scheme, KundaliSpecialPointsConventions.PadaRules, null, null, null, null, [], null,
                [new KundaliUnsupportedField("jaimini", reason)]);
    }

    public async Task<KundaliUpagrahasSection> GetUpagrahasAsync(ClaimsPrincipal user, Guid profileId,
        CancellationToken token)
    {
        var (input, engine) = await CalculateAsync(user, profileId, token);
        var published = Published(engine);

        // Every upagraha is derived from the Sun's position at birth (Gulika and Mandi from the birth day's frame), so an
        // inexact birth time or a withheld graha withholds the section.
        var reason = TimeReason(input.BirthTimeMode)
                     ?? (!HasAllNine(published) ? KundaliUnsupportedReasons.UnvalidatedReference : null);
        return reason is null
            ? specialPoints.Upagrahas(input, published, engine.SiderealAscendantLongitude)
            : new KundaliUpagrahasSection(KundaliSpecialPointsConventions.UpagrahaRules, [], null, null,
                [new KundaliUnsupportedField("upagrahas", reason)]);
    }

    private static KundaliEngineGrahaPosition[] Published(KundaliEngineResult engine) =>
        (engine.GrahaPositions ?? []).Where(graha => graha.SiderealLongitude.HasValue).ToArray();

    private static bool HasAllNine(IReadOnlyList<KundaliEngineGrahaPosition> published) =>
        NineGrahas.All(name => published.Any(graha => graha.Graha == name));

    private static string? TimeReason(BirthTimeMode mode) => mode switch
    {
        BirthTimeMode.Unknown => KundaliUnsupportedReasons.BirthTimeUnknown,
        BirthTimeMode.Approximate => KundaliUnsupportedReasons.BirthTimeApproximate,
        _ => null,
    };

    private async Task<(KundaliEngineInput Input, KundaliEngineResult Engine)> CalculateAsync(ClaimsPrincipal user,
        Guid profileId, CancellationToken token)
    {
        if (profileId == Guid.Empty) throw new ResourceNotFoundException(KundaliErrors.ProfileNotFound);
        var display = await profiles.GetDisplayAsync(user, profileId, token)
                      ?? throw new ResourceNotFoundException(KundaliErrors.ProfileNotFound);
        var metadata = await metadataReader.GetAsync(user, token);

        var input = new KundaliEngineInput(display.BirthDate, display.BirthTimeMode, display.BirthTime,
            display.Latitude, display.Longitude, display.TimezoneId, metadata.Ayanamsa);
        return (input, calculationEngine.Calculate(input));
    }

    private static KundaliKpSection Withheld(string reason) => new(KundaliKpConventions.Ayanamsa, null,
        KundaliKpConventions.HouseSystem, KundaliKpConventions.NodeConvention, [], [], [], [],
        [new KundaliUnsupportedField("kp", reason)]);

    private static bool ZoneIsResolvable(string timezone)
    {
        if (string.IsNullOrWhiteSpace(timezone)) return false;
        try
        {
            _ = TimeZoneInfo.FindSystemTimeZoneById(timezone);
            return true;
        }
        catch (TimeZoneNotFoundException)
        {
            return false;
        }
        catch (InvalidTimeZoneException)
        {
            return false;
        }
    }
}
