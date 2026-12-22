using Microsoft.Extensions.DependencyInjection;
using MyVedicStar.Astronomy.Calculation;
using MyVedicStar.Astronomy.Core;
using MyVedicStar.Kundali.Calculation;
using MyVedicStar.VedicProfiles.Shared;

namespace MyVedicStar.Kundali.Tests.Unit;

/// <summary>
/// Rahu and Ketu pass the planetary reference gate on the same evidence as the Moon: a Meeus mean-definition identity.
/// </summary>
/// <remarks>
/// <para>Rahu was withheld only because <c>astronomy/planetary-references.json</c> had no row for it - the production
/// (analytical) provider has always computed the mean node from Meeus AA eq. 47.7. The rows added for it are that
/// identity at the six instants the Sun and Moon rows already use, and Ketu's rows are the definitional +180°.</para>
/// <para>These tests run the REAL analytical provider against the REAL checked-in file, so a reference row that the
/// provider does not reproduce, or a file that stops loading, fails here rather than in production.</para>
/// </remarks>
public sealed class NodeReferencePublicationTests
{
    /// <summary>Tolerance of a Meeus mean-definition identity row, as checked in (arcseconds).</summary>
    private const double IdentityToleranceArcseconds = 0.01;

    [Fact]
    public void The_checked_in_file_carries_rahu_and_ketu_at_the_mean_identity_precision()
    {
        var references = CheckedInReferences();

        var rahu = references.Where(reference => reference.Graha == Graha.Rahu).ToArray();
        var ketu = references.Where(reference => reference.Graha == Graha.Ketu).ToArray();

        Assert.Equal(6, rahu.Length);
        Assert.Equal(rahu.Select(row => row.JulianDayUt), ketu.Select(row => row.JulianDayUt));
        Assert.All(rahu.Concat(ketu), row => Assert.Equal(IdentityToleranceArcseconds, row.ToleranceArcseconds));
        Assert.All(rahu, row => Assert.Contains("eq. 47.7", row.Source));

        // Ketu is the descending node: the same mean orbit, exactly opposite.
        foreach (var row in rahu)
        {
            var opposite = ketu.Single(candidate => candidate.JulianDayUt == row.JulianDayUt);
            Assert.Equal(0, SignedArcseconds(opposite.TropicalLongitudeDegrees, row.TropicalLongitudeDegrees + 180),
                IdentityToleranceArcseconds);
        }
    }

    [Fact]
    public void The_production_provider_reproduces_every_node_reference_row_within_its_tolerance()
    {
        // Ayanamsa 0 makes the provider's sidereal output the tropical longitude the rows record.
        var provider = AnalyticalProvider();

        foreach (var row in CheckedInReferences().Where(row => row.Graha is Graha.Rahu or Graha.Ketu))
        {
            var computed = provider.GetSiderealPositions(row.JulianDayUt, 0)
                .Single(position => position.Graha == row.Graha).SiderealLongitude!.Value;

            Assert.True(Math.Abs(SignedArcseconds(computed, row.TropicalLongitudeDegrees)) <= row.ToleranceArcseconds,
                $"{row.Graha} at JD {row.JulianDayUt}: provider {computed}, reference {row.TropicalLongitudeDegrees}");
        }
    }

    [Fact]
    public void The_mean_node_matches_the_value_meeus_prints_in_worked_example_22a()
    {
        // Meeus, Astronomical Algorithms (2nd ed.), example 22.a: 1987 April 10, 0h TD (JDE 2446895.5) gives
        // Omega = 11.2531 degrees. A published number, independent of our generator. The provider takes UT, so the
        // instant is moved back by Delta T for 1987 (~55.3 s; an error of a few seconds moves the node by ~1e-6 deg).
        const double jdeExample = 2446895.5;
        const double deltaTSeconds = 55.3;

        var rahu = AnalyticalProvider().GetSiderealPositions(jdeExample - (deltaTSeconds / 86400.0), 0)
            .Single(position => position.Graha == Graha.Rahu);

        // Meeus prints four decimals: half a unit in the last place is the published precision.
        Assert.Equal(11.2531, rahu.SiderealLongitude!.Value, 0.00005);
        Assert.True(rahu.Retrograde);
    }

    [Fact]
    public void With_the_checked_in_file_all_nine_natal_grahas_publish_and_ketu_opposes_rahu()
    {
        using var services = new ServiceCollection().AddAstronomy().BuildServiceProvider();
        var engine = new KundaliEngine(services.GetRequiredService<IEphemeris>(),
            services.GetRequiredService<IAyanamsa>())
        {
            GrahaProvider = services.GetRequiredService<IGrahaPositionsProvider>(),
            PlanetaryReferences = CheckedInReferences(),
        };

        var result = engine.Calculate(new KundaliCalculationRequest(new DateOnly(1990, 4, 12), BirthTimeMode.Known,
            new TimeOnly(6, 15), 13.0827m, 80.2707m, "Asia/Kolkata", "Lahiri"));

        var grahas = result.GrahaPositions!;
        Assert.Empty(grahas.Withheld);
        Assert.Equal(9, grahas.Published.Count);
        Assert.DoesNotContain(result.Gaps, gap => gap.Path.StartsWith("GrahaPositions", StringComparison.Ordinal));

        var rahu = grahas.Published.Single(graha => graha.Graha == "Rahu");
        var ketu = grahas.Published.Single(graha => graha.Graha == "Ketu");
        Assert.Equal(180, PlanetaryDignity.AngularSeparation(rahu.SiderealLongitude!.Value, ketu.SiderealLongitude!.Value),
            6);
        // The mean nodes always regress; the Sun never does. Both are stated by the provider, not inferred here.
        Assert.True(rahu.Retrograde);
        Assert.True(ketu.Retrograde);
        Assert.False(grahas.Published.Single(graha => graha.Graha == "Sun").Retrograde);

        // With both nodes and the seven classical grahas published, Kaal Sarp is a finished verdict instead of
        // "indeterminate"; Manglik still needs the ascendant and stays honestly indeterminate.
        var yogas = Yogas.Evaluate(grahas.Published.ToDictionary(graha => graha.Graha,
                graha => KundaliEngine.SignOf(graha.SiderealLongitude!.Value), StringComparer.Ordinal),
            grahas.Published.ToDictionary(graha => graha.Graha, graha => graha.SiderealLongitude!.Value,
                StringComparer.Ordinal));
        Assert.Contains(yogas.Assessments, assessment => assessment.Code == "kaal-sarp" && assessment.Complete);
        Assert.Contains(yogas.Indeterminate, assessment => assessment.Code == "manglik");
    }

    private static IGrahaPositionsProvider AnalyticalProvider()
    {
        // AddAstronomy() selects the analytical provider by name - the one production pins.
        var services = new ServiceCollection().AddAstronomy().BuildServiceProvider();
        return services.GetRequiredService<IGrahaPositionsProvider>();
    }

    private static IReadOnlyList<PlanetaryReference> CheckedInReferences()
    {
        var root = new DirectoryInfo(AppContext.BaseDirectory);
        while (root is not null && !File.Exists(Path.Combine(root.FullName, "astronomy", PlanetaryReferences.FileName)))
            root = root.Parent;
        Assert.NotNull(root);
        return PlanetaryReferences.Load(root!.FullName);
    }

    private static double SignedArcseconds(double first, double second)
    {
        var difference = (first - second) % 360.0;
        if (difference >= 180) difference -= 360;
        if (difference < -180) difference += 360;
        return difference * 3600.0;
    }
}
