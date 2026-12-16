using MyVedicStar.Astronomy.Calculation;
using MyVedicStar.Astronomy.Core;
using MyVedicStar.Kundali.Calculation;

namespace MyVedicStar.Kundali.Tests.Unit;

/// <summary>
/// api#318 (owner Option A - SPICE accepted). With a SPICE-(DE440)-provider reference row for the five planets,
/// a planet that has a reference publishes its longitude and the yoga rules that need it become Evaluated
/// instead of indeterminate. The withholding path is unchanged where no reference exists.
/// </summary>
public sealed class PlanetaryReferencePublicationTests
{
    private static readonly DateOnly BirthDate = new(1990, 5, 14);

    private static KundaliCalculationRequest Request() =>
        new(BirthDate, MyVedicStar.VedicProfiles.Shared.BirthTimeMode.Known, new TimeOnly(6, 45),
            12.9716m, 77.5946m, "Asia/Kolkata", "Lahiri");

    private static KundaliEngine Engine(KundaliCalculationRequest request, IReadOnlyList<PlanetaryReference> references) =>
        new(new StubEphemeris(), new StubAyanamsa())
        {
            GrahaProvider = new StubProvider(),
            PlanetaryReferences = references,
        };

    /// <summary>The five planet rows as checked in (J2000, SPICE DE440 provider, capability-limit tolerance).</summary>
    private static IReadOnlyList<PlanetaryReference> FivePlanets() =>
    [
        new PlanetaryReference(Graha.Mercury, 2451545.0, 271.8892826944, 1.085, "SPICE DE440"),
        new PlanetaryReference(Graha.Venus,   2451545.0, 241.5657895090, 2.318, "SPICE DE440"),
        new PlanetaryReference(Graha.Mars,    2451545.0, 327.9633022844, 3.649, "SPICE DE440"),
        new PlanetaryReference(Graha.Jupiter, 2451545.0,  25.2530868057, 1.747, "SPICE DE440"),
        new PlanetaryReference(Graha.Saturn,  2451545.0,  40.3956627357, 3.316, "SPICE DE440"),
    ];

    /// <summary>Sun and Moon (their published 0.01" Meeus rows) plus the five planets - the shipped full set.</summary>
    private static IReadOnlyList<PlanetaryReference> SunMoonAndFivePlanets() =>
        [.. SunAndMoon(), .. FivePlanets()];

    private static IReadOnlyList<PlanetaryReference> SunAndMoon() =>
    [
        new PlanetaryReference(Graha.Sun, 2451545.0, 280.3770985157, 0.01, "Meeus AA 25.2-25.5"),
        new PlanetaryReference(Graha.Moon, 2451545.0, 218.3261866436, 0.01, "Meeus AA eq. 47.1"),
    ];

    [Fact]
    public void A_planet_with_a_reference_publishes_and_its_yoga_rules_evaluate()
    {
        var result = Engine(Request(), SunMoonAndFivePlanets()).Calculate(Request());

        var grahas = result.GrahaPositions!;
        foreach (var name in new[] { "Mercury", "Venus", "Mars", "Jupiter", "Saturn" })
        {
            var g = grahas.Grahas.Single(x => x.Graha == name);
            Assert.NotNull(g.SiderealLongitude);
            Assert.NotNull(g.Sign);
            // A published row carries no withholding reason and is not reported as an unvalidated-reference gap.
            Assert.Null(g.Reason);
            Assert.DoesNotContain(result.Gaps,
                gap => gap.Path == "GrahaPositions." + name && gap.Reason == KundaliCalculationReasons.UnvalidatedReference);
        }

        // With the five planets published the sign map carries the classical grahas the catalogue needs; a rule
        // that needs a graha nobody publishes (e.g. the nodes) still reports it by name. Sign is the sign name
        // (e.g. "Aries"); Yogas.Evaluate takes the 0..11 index, so map like the facade does.
        var signs = grahas.Grahas
            .Where(g => g.SiderealLongitude.HasValue && g.Sign is not null)
            .ToDictionary(g => g.Graha,
                g => MyVedicStar.Kundali.Shared.KundaliSigns.All
                    .Select((name, index) => (name, index))
                    .First(x => string.Equals(x.name, g.Sign, StringComparison.Ordinal)).index,
                StringComparer.Ordinal);
        var yogas = Yogas.Evaluate(signs);
        // Before the reference rows every assessment was indeterminate because Jupiter/Mars/Mercury were withheld.
        // With them published, at least the Moon+Jupiter rule (gaja-kesari) evaluates.
        Assert.Contains(yogas.Assessments, a => a.Code == "gaja-kesari");
        Assert.DoesNotContain(yogas.Indeterminate, a => a.Code == "gaja-kesari");
    }

    [Fact]
    public void A_planet_without_a_reference_is_still_withheld()
    {
        // Sun and Moon only: the five planets stay withheld, exactly as before the reference rows existed.
        var result = Engine(Request(), SunAndMoon()).Calculate(Request());

        var grahas = result.GrahaPositions!;
        foreach (var name in new[] { "Mercury", "Venus", "Mars", "Jupiter", "Saturn" })
        {
            var g = grahas.Grahas.Single(x => x.Graha == name);
            Assert.Null(g.SiderealLongitude);
            Assert.Contains("independent reference", g.Reason);
            Assert.Contains(result.Gaps,
                gap => gap.Path == "GrahaPositions." + name && gap.Reason == KundaliCalculationReasons.UnvalidatedReference);
        }
    }

    private sealed class StubEphemeris : IEphemeris
    {
        public double GetSunLongitude(double julianDayUt) => 51.5;
        public double GetMoonLongitude(double julianDayUt) => 154.25;
        public EquatorialCoordinates GetSunEquatorial(double julianDayUt) => new(0, 0);
        public LunarEquatorialCoordinates GetMoonEquatorial(double julianDayUt) => new(0, 0, 0);
    }

    private sealed class StubAyanamsa : IAyanamsa
    {
        public double GetDegrees(double julianDayUt) => 23.85;
    }

    private sealed class StubProvider : IGrahaPositionsProvider
    {
        public GrahaSupport GetSupport() => new(Enum.GetValues<Graha>()
            .Select(graha => new GrahaSupportEntry(graha, true, null)).ToArray());

        public IReadOnlyList<GrahaPosition> GetSiderealPositions(double julianDayUt, double ayanamsaDegrees) =>
            Enum.GetValues<Graha>()
                .Select((graha, index) => new GrahaPosition(graha, index * 20d, index, 0d, false, 1d,
                    GrahaReasonCodes.Validated, null))
                .ToArray();
    }
}
