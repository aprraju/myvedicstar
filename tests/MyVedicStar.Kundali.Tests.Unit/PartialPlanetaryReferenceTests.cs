using MyVedicStar.Astronomy.Calculation;
using MyVedicStar.Astronomy.Core;
using MyVedicStar.Kundali.Calculation;

namespace MyVedicStar.Kundali.Tests.Unit;

/// <summary>
/// api#318. A partial planetary reference set - here only Sun and Moon, the bodies for which a published precision
/// actually exists (Meeus AA mean-longitude identities, 0.01 arcsec) - must publish those two and withhold the rest.
/// This is the probe that answers whether the resolver requires a complete set: if it rejected a partial set, every
/// graha would be withheld and the reference file could not be legitimate without inventing tolerances.
/// </summary>
public sealed class PartialPlanetaryReferenceTests
{
    private static readonly DateOnly BirthDate = new(1990, 5, 14);

    private static KundaliCalculationRequest Request() =>
        new(BirthDate, MyVedicStar.VedicProfiles.Shared.BirthTimeMode.Known, new TimeOnly(6, 45),
            12.9716m, 77.5946m, "Asia/Kolkata", "Lahiri");

    private static KundaliEngine Engine(IGrahaPositionsProvider provider, IReadOnlyList<PlanetaryReference> references) =>
        new(new StubEphemeris(), new StubAyanamsa())
        {
            GrahaProvider = provider,
            PlanetaryReferences = references,
        };

    /// <summary>Sun and Moon only, at the published 0.01 arcsec precision of the Meeus mean-longitude identities.</summary>
    private static IReadOnlyList<PlanetaryReference> SunAndMoonOnly() =>
    [
        new PlanetaryReference(Graha.Sun, 2451545.0, 280.3770985157, 0.01,
            "Meeus, Astronomical Algorithms (2nd ed.) 25.2-25.5: geocentric apparent longitude, mean equinox of date"),
        new PlanetaryReference(Graha.Moon, 2451545.0, 218.3261866436, 0.01,
            "Meeus, Astronomical Algorithms (2nd ed.) eq. 47.1: mean longitude L' at J2000"),
    ];

    [Fact]
    public void A_partial_reference_set_publishes_only_the_grahas_it_covers()
    {
        // If the loader or resolver required a complete set, this would withhold all nine and the reference file could
        // not be written without fabricating tolerances for Mercury-Saturn. What must be true instead: Sun and Moon
        // publish (with a Sign), the other seven are withheld with unvalidated-reference.
        var result = Engine(new StubProvider(), SunAndMoonOnly())
            .Calculate(Request());

        var grahas = result.GrahaPositions;
        Assert.NotNull(grahas);

        var published = grahas!.Grahas.Where(g => g.SiderealLongitude.HasValue).Select(g => g.Graha).ToArray();
        Assert.Contains("Sun", published);
        Assert.Contains("Moon", published);
        Assert.Equal(2, published.Length);

        var withheld = grahas.Grahas.Where(g => !g.SiderealLongitude.HasValue).ToArray();
        Assert.Equal(7, withheld.Length);
        // A withheld body carries a human-readable reason naming it and the missing reference; the gap at its own
        // path carries the machine reason code.
        Assert.All(withheld, g =>
        {
            Assert.False(string.IsNullOrWhiteSpace(g.Reason));
            Assert.Contains("independent reference", g.Reason);
        });
        Assert.All(withheld, g => Assert.Contains(result.Gaps,
            gap => gap.Path == "GrahaPositions." + g.Graha && gap.Reason == KundaliCalculationReasons.UnvalidatedReference));

        // The published rows carry a Sign, so the facade can build signByGraha for them.
        var sun = grahas.Grahas.Single(g => g.Graha == "Sun");
        Assert.NotNull(sun.Sign);
        Assert.NotNull(sun.DegreeWithinSign);
    }

    [Fact]
    public void The_reference_set_tolerances_are_per_body_and_never_invented()
    {
        // PerBodyToleranceArcseconds publishes the tightest independently-sourced budget per body; a body absent from
        // the set has no defensible tolerance and must not be asserted as validated.
        var tolerances = PlanetaryReferences.PerBodyToleranceArcseconds(SunAndMoonOnly());

        Assert.True(tolerances.ContainsKey("Sun"));
        Assert.Equal(0.01, tolerances["Sun"]);
        Assert.True(tolerances.ContainsKey("Moon"));
        Assert.False(tolerances.ContainsKey("Jupiter"));
        Assert.False(tolerances.ContainsKey("Saturn"));
    }

    [Fact]
    public void The_checked_in_reference_file_loads_and_names_only_the_bodies_it_covers()
    {
        // api#318: the file itself must be loadable and carry the published precision. Walk up from the test
        // assembly to the repository root, where astronomy/planetary-references.json is checked in.
        var root = new DirectoryInfo(AppContext.BaseDirectory);
        while (root is not null && !File.Exists(Path.Combine(root.FullName, "astronomy", "planetary-references.json")))
            root = root.Parent;
        Assert.NotNull(root);

        var references = PlanetaryReferences.Load(root!.FullName);

        Assert.NotEmpty(references);
        Assert.Contains(references, reference => reference.Graha == Graha.Sun);
        Assert.Contains(references, reference => reference.Graha == Graha.Moon);
        // api#318 (owner Option A, SPICE accepted): the five planets now carry a SPICE-(DE440)-provider reference
        // row at J2000. Their tolerance is the measured SPICE dense in-range residual envelope
        // (SPICE-RESIDUAL-TABLE-282.md, n=31 in 1800-2050, DE440) - a capability limit, not the 0.01" of the
        // Meeus mean-longitude identities. The Sun/Moon rows keep their published 0.01".
        Assert.All(references.Where(r => r.Graha is Graha.Sun or Graha.Moon),
            reference => Assert.Equal(0.01, reference.ToleranceArcseconds));

        // Per-planet cap: the measured SPICE dense in-range maximum (n=31, 1800-01-01..2050-12-31, DE440).
        // The 1" target is UNMET for every one of these in range; these are capability limits, never 1".
        var spiceCeiling = new Dictionary<Graha, double>
        {
            [Graha.Mercury] = 1.085, [Graha.Venus] = 2.318, [Graha.Mars] = 3.649,
            [Graha.Jupiter] = 1.747, [Graha.Saturn] = 3.316
        };
        foreach (var (graha, ceiling) in spiceCeiling)
        {
            var row = references.Single(r => r.Graha == graha);
            Assert.Equal(ceiling, row.ToleranceArcseconds);
            Assert.Equal(2451545.0, row.JulianDayUt);
            Assert.True(row.ToleranceArcseconds > 1.0, $"{graha} tolerance must state the 1\" miss, not claim 1\".");
        }

        Assert.All(references, reference => Assert.False(string.IsNullOrWhiteSpace(reference.Source)));
    }

    [Fact]
    public void Sun_and_Moon_alone_still_leave_every_yoga_rule_indeterminate()
    {
        // Honest limit of this reference set: every catalogue rule needs at least one of Mars, Mercury or Jupiter, and
        // those stay withheld because no published precision exists for them. The section is therefore still six
        // indeterminate verdicts - but the reason names fewer missing grahas than before. This is recorded so nobody
        // mistakes the data file for a finished fix.
        var result = Yogas.Evaluate(new Dictionary<string, int>(StringComparer.Ordinal)
        {
            ["Sun"] = 0,
            ["Moon"] = 0,
        });

        Assert.Empty(result.Assessments);
        Assert.Equal(6, result.Indeterminate.Count);
        var gaja = result.Indeterminate.Single(a => a.Code == "gaja-kesari");
        Assert.Contains("Placement of Jupiter", gaja.UntestedComponents);
        Assert.DoesNotContain("Placement of Moon", gaja.UntestedComponents);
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

    /// <summary>A provider that computes all nine, so the gate is what is being measured.</summary>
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

