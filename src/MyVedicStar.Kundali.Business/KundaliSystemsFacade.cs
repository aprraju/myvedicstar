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
}

internal sealed class KundaliSystemsFacade(IKundaliProfileReader profiles, IKundaliAstronomyMetadataReader metadataReader,
    IKundaliCalculationEngine calculationEngine, IKundaliKpRules kpRules, TimeProvider clock) : IKundaliSystemsFacade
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
