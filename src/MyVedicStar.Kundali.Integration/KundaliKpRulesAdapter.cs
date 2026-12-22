using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using MyVedicStar.Astronomy.Calculation;
using MyVedicStar.Kundali.Business;
using MyVedicStar.Kundali.Calculation;
using MyVedicStar.Kundali.Shared;

namespace MyVedicStar.Kundali.Integration;

/// <summary>Adapts the pure KP calculation to the business port: maps types, adds sign and nakshatra labels, and
/// nothing else.</summary>
internal sealed class KundaliKpRulesAdapter(IEphemeris ephemeris, IAyanamsa ayanamsa, ISunEventCalculator sunEvents)
    : IKundaliKpRules
{
    /// <summary>The same reference set the natal ascendant is gated on, so KP never publishes a rising degree the
    /// engine itself would withhold.</summary>
    private static readonly Lazy<AscendantValidation> Gate =
        new(() => AscendantCalculator.Validate(AscendantReferenceSet.Load()));

    private KpEngine Engine => new(ephemeris, ayanamsa, sunEvents, Gate.Value);

    public KundaliKpSection Cast(KundaliEngineInput birth, IReadOnlyList<KundaliEngineGrahaPosition> lahiriGrahas)
    {
        ArgumentNullException.ThrowIfNull(birth);
        ArgumentNullException.ThrowIfNull(lahiriGrahas);

        var chart = Engine.Cast(
            new KundaliCalculationRequest(birth.BirthDate, birth.BirthTimeMode, birth.BirthTime, birth.Latitude,
                birth.Longitude, birth.TimezoneId, birth.Ayanamsa),
            lahiriGrahas.Select(graha => (graha.Graha, graha.SiderealLongitude!.Value, graha.Retrograde)).ToArray());

        return new KundaliKpSection(KundaliKpConventions.Ayanamsa, chart.AyanamsaDegrees,
            KundaliKpConventions.HouseSystem, KundaliKpConventions.NodeConvention,
            chart.Planets.Select(planet =>
            {
                var (nakshatra, pada) = KundaliNakshatras.Of(planet.Longitude);
                return new KundaliKpPlanet(planet.Planet, planet.Longitude, SignOf(planet.Longitude), nakshatra, pada,
                    planet.Retrograde, planet.House, ToPort(planet.Lords));
            }).ToArray(),
            chart.Cusps.Select(cusp =>
            {
                var (nakshatra, pada) = KundaliNakshatras.Of(cusp.Longitude);
                return new KundaliKpCusp(cusp.House, cusp.Longitude, SignOf(cusp.Longitude), nakshatra, pada,
                    ToPort(cusp.Lords));
            }).ToArray(),
            chart.HouseSignificators.Select(house => new KundaliKpHouseSignificators(house.House, house.Level1,
                house.Level2, house.Level3, house.Level4)).ToArray(),
            chart.PlanetSignificators.Select(planet => new KundaliKpPlanetSignificators(planet.Planet,
                planet.StarLord, planet.Level1, planet.Level2, planet.Level3, planet.Level4)).ToArray(),
            []);
    }

    public KundaliKpRulingPlanets RulingPlanets(DateTimeOffset at, decimal latitude, decimal longitude,
        string timezoneId)
    {
        var ruling = Engine.Ruling(at, (double)latitude, (double)longitude, timezoneId);
        var unsupported = new List<KundaliUnsupportedField>();
        if (ruling.Ascendant is null)
            unsupported.Add(new KundaliUnsupportedField("ascendant", KundaliUnsupportedReasons.UnvalidatedReference));
        if (ruling.DayLord is null)
            unsupported.Add(new KundaliUnsupportedField("dayLord", KundaliCalculationReasons.NoSunriseOrSunset));

        var ascendant = ruling.AscendantLords is { } lords ? ToPort(lords) : null;
        var moon = ToPort(ruling.MoonLords);
        return new KundaliKpRulingPlanets(at, timezoneId, ruling.Ascendant, ascendant, ruling.Moon, moon,
            ruling.DayLord, KpRulingPlanetsCalculator.Ordered(ruling.AscendantLords, ruling.MoonLords, ruling.DayLord),
            unsupported);
    }

    private static string SignOf(double longitude) => KundaliSigns.NameOf((int)Math.Floor(longitude / 30.0) % 12);

    private static KundaliKpLords ToPort(KpLords lords) =>
        new(lords.SignLord, lords.StarLord, lords.SubLord, lords.SubSubLord);
}

public static class KundaliKpRulesRegistration
{
    /// <summary>Registers the real KP rules. Needs the astronomy services for the ephemeris and sunrise.</summary>
    public static IServiceCollection AddKundaliKpRules(this IServiceCollection services)
    {
        services.Replace(ServiceDescriptor.Scoped<IKundaliKpRules, KundaliKpRulesAdapter>());
        return services;
    }
}
