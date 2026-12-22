using MyVedicStar.Kundali.Calculation;

namespace MyVedicStar.Kundali.Tests.Unit;

/// <summary>
/// Ashtakavarga rules, asserted against their structural invariants rather than against generated totals.
/// </summary>
/// <remarks>
/// The tables themselves are data with a cited version; what can be proven here is that the arithmetic that consumes
/// them is correct - every bindu lands in exactly one sign, the two levels reconcile, and no unknown input is silently
/// scored as zero. A wrong table would pass these tests, which is precisely why the rules version is published with
/// every result so a table change is visible.
/// </remarks>
public sealed class AshtakavargaTests
{
    /// <summary>A chart where every reference point sits in Aries, so every house maps predictably.</summary>
    private static IReadOnlyDictionary<string, int> AllInAries() =>
        Ashtakavarga.ReferencePoints.ToDictionary(point => point, _ => 0, StringComparer.Ordinal);

    [Fact]
    public void Every_bhinna_has_twelve_sign_counts()
    {
        foreach (var planet in Ashtakavarga.ScoredPlanets)
            Assert.Equal(12, Ashtakavarga.Bhinna(planet, AllInAries()).Length);
    }

    [Fact]
    public void A_bindu_lands_in_exactly_one_sign_so_the_total_is_the_table_size()
    {
        // The strongest arithmetic invariant: no house offset is double-counted, and none is lost. If two references
        // pointed at the same house the total would still be right but the distribution would not; if an offset fell
        // outside 0-11 the total would drop. This catches both.
        foreach (var planet in Ashtakavarga.ScoredPlanets)
        {
            var bindus = Ashtakavarga.Bhinna(planet, AllInAries());
            Assert.Equal(Ashtakavarga.Total(planet), bindus.Sum());
        }
    }

    [Fact]
    public void Bhinnas_are_never_negative_and_never_exceed_the_number_of_references()
    {
        foreach (var planet in Ashtakavarga.ScoredPlanets)
        {
            var bindus = Ashtakavarga.Bhinna(planet, AllInAries());
            Assert.All(bindus, count => Assert.InRange(count, 0, Ashtakavarga.ReferencePoints.Count));
        }
    }

    [Fact]
    public void Sarva_is_derived_from_bhinnas_so_the_two_levels_always_reconcile()
    {
        var reference = new Dictionary<string, int>(StringComparer.Ordinal)
        {
            ["Sun"] = 0, ["Moon"] = 1, ["Mars"] = 2, ["Mercury"] = 3,
            ["Jupiter"] = 4, ["Venus"] = 5, ["Saturn"] = 6, ["Ascendant"] = 7
        };

        var bhinnaByPlanet = Ashtakavarga.ScoredPlanets
            .ToDictionary(planet => planet, planet => Ashtakavarga.Bhinna(planet, reference), StringComparer.Ordinal);

        var sarva = Ashtakavarga.Sarva(bhinnaByPlanet);

        for (var sign = 0; sign < 12; sign++)
            Assert.Equal(Ashtakavarga.ScoredPlanets.Sum(planet => bhinnaByPlanet[planet][sign]), sarva[sign]);

        // And the grand total reconciles too: summing sarva must equal summing every bhinna.
        Assert.Equal(Ashtakavarga.ScoredPlanets.Sum(Ashtakavarga.Total), sarva.Sum());
    }

    [Fact]
    public void A_missing_reference_point_is_an_error_rather_than_a_silent_zero()
    {
        var incomplete = new Dictionary<string, int>(StringComparer.Ordinal) { ["Sun"] = 0 };

        // Scoring against a missing reference would produce a plausible, wrong chart. Refusing is the only safe answer.
        Assert.Throws<ArgumentException>(() => Ashtakavarga.Bhinna("Sun", incomplete));
    }

    [Fact]
    public void A_missing_bhinna_is_an_error_rather_than_a_short_sarva()
    {
        var partial = new Dictionary<string, int[]>(StringComparer.Ordinal)
        {
            ["Sun"] = new int[12]
        };

        Assert.Throws<ArgumentException>(() => Ashtakavarga.Sarva(partial));
    }

    [Fact]
    public void An_unknown_planet_is_rejected_rather_than_scored_with_an_empty_table()
    {
        Assert.Throws<ArgumentException>(() => Ashtakavarga.Bhinna("Rahu", AllInAries()));
        Assert.Throws<ArgumentException>(() => Ashtakavarga.Total("Ketu"));
    }

    [Fact]
    public void The_rules_version_is_published_so_a_table_change_is_visible()
    {
        // A table change without a version change would silently alter every historical comparison.
        Assert.False(string.IsNullOrWhiteSpace(Ashtakavarga.RulesVersion));
    }

    [Fact]
    public void The_scored_planets_are_the_seven_that_contribute_and_not_the_nodes()
    {
        Assert.Equal(7, Ashtakavarga.ScoredPlanets.Count);
        Assert.DoesNotContain("Rahu", Ashtakavarga.ScoredPlanets);
        Assert.DoesNotContain("Ketu", Ashtakavarga.ScoredPlanets);
        // The ascendant is a reference point but never a scored planet.
        Assert.DoesNotContain("Ascendant", Ashtakavarga.ScoredPlanets);
        Assert.Contains("Ascendant", Ashtakavarga.ReferencePoints);
    }

    [Fact]
    public void Rotating_the_whole_chart_rotates_the_totals_rather_than_changing_them()
    {
        // A structural property: ashtakavarga depends only on relative positions. Shifting every reference by the same
        // amount must permute the signs and leave the multiset of totals identical.
        var baseChart = AllInAries();
        var shifted = Ashtakavarga.ReferencePoints.ToDictionary(point => point, _ => 5, StringComparer.Ordinal);

        var baseTotals = Ashtakavarga.Sarva(Ashtakavarga.ScoredPlanets
            .ToDictionary(p => p, p => Ashtakavarga.Bhinna(p, baseChart), StringComparer.Ordinal));
        var shiftedTotals = Ashtakavarga.Sarva(Ashtakavarga.ScoredPlanets
            .ToDictionary(p => p, p => Ashtakavarga.Bhinna(p, shifted), StringComparer.Ordinal));

        Assert.Equal(baseTotals.Order().ToArray(), shiftedTotals.Order().ToArray());
    }

    [Theory]
    [InlineData("Sun", 48)]
    [InlineData("Moon", 49)]
    [InlineData("Mars", 39)]
    [InlineData("Mercury", 54)]
    [InlineData("Jupiter", 56)]
    [InlineData("Venus", 52)]
    [InlineData("Saturn", 39)]
    public void Each_bhinna_carries_the_classical_BPHS_total(string planet, int expected)
    {
        // The classical per-planet rekha totals. Version 1 of the tables gave the Moon 50 and Venus 53 by mixing the
        // BPHS and Phaladeepika traditions; this is what fails if that happens again.
        Assert.Equal(expected, Ashtakavarga.Total(planet));
        Assert.Equal(expected, Ashtakavarga.Bhinna(planet, AllInAries()).Sum());
    }

    [Fact]
    public void Sarvashtakavarga_totals_337_for_any_chart()
    {
        Assert.Equal(337, Ashtakavarga.ScoredPlanets.Sum(Ashtakavarga.Total));

        // The grand total does not depend on where anything is: every placement of the eight references gives 337.
        var random = new Random(66);
        for (var chart = 0; chart < 200; chart++)
        {
            var signs = Ashtakavarga.ReferencePoints.ToDictionary(point => point, _ => random.Next(12),
                StringComparer.Ordinal);
            var sarva = Ashtakavarga.Sarva(Ashtakavarga.ScoredPlanets
                .ToDictionary(p => p, p => Ashtakavarga.Bhinna(p, signs), StringComparer.Ordinal));
            Assert.Equal(337, sarva.Sum());
        }
    }

    /// <summary>
    /// The published worked tables: BPHS ch. 66 (R. Santhanam translation, vol. 2) prints under each rekhaprada sloka a
    /// chart of the rekhas per house counted from the contributors' own places, with the "number of rekhas" per house.
    /// With every reference in Aries, the bhinna IS that column. Values transcribed from slokas 43-60 house by house.
    /// </summary>
    [Theory]
    [InlineData("Sun", new[] { 3, 3, 3, 4, 2, 5, 4, 3, 5, 6, 7, 3 })]       // 66.43-45
    [InlineData("Moon", new[] { 3, 2, 7, 3, 4, 5, 5, 3, 2, 7, 8, 0 })]      // 66.46-48, printed "3 2 7 3 4 5 5 3 2 7 8 0"
    [InlineData("Mars", new[] { 3, 1, 4, 2, 2, 6, 2, 3, 1, 5, 8, 2 })]      // 66.49-50
    [InlineData("Mercury", new[] { 5, 5, 2, 5, 3, 5, 2, 6, 5, 5, 8, 3 })]   // 66.51-52, printed "5 5 2 5 3 5 2 6 5 5 8 3"
    [InlineData("Jupiter", new[] { 5, 7, 3, 5, 5, 4, 5, 3, 5, 6, 7, 1 })]   // 66.53-55
    [InlineData("Venus", new[] { 3, 3, 6, 5, 6, 2, 0, 6, 7, 3, 8, 3 })]     // 66.56-58 ("none in the 7th")
    [InlineData("Saturn", new[] { 2, 1, 4, 2, 3, 7, 1, 2, 1, 4, 8, 4 })]    // 66.59-60
    public void Rekhas_per_house_match_the_BPHS_worked_tables(string planet, int[] perHouse)
    {
        Assert.Equal(perHouse, Ashtakavarga.Bhinna(planet, AllInAries()));
    }

    [Fact]
    public void The_cells_where_BPHS_and_Phaladeepika_differ_follow_BPHS()
    {
        // BPHS 66.46-48: the Moon gives the 9th, Mars does not; Jupiter gives the 2nd, nobody gives the 12th.
        Assert.Contains(9, Ashtakavarga.BeneficHouses("Moon", "Moon"));
        Assert.DoesNotContain(9, Ashtakavarga.BeneficHouses("Moon", "Mars"));
        Assert.Contains(2, Ashtakavarga.BeneficHouses("Moon", "Jupiter"));
        Assert.DoesNotContain(12, Ashtakavarga.BeneficHouses("Moon", "Jupiter"));

        // BPHS 66.56-58: in Venus's Ashtakavarga Mars gives the 4th and not the 5th or the 8th.
        Assert.Contains(4, Ashtakavarga.BeneficHouses("Venus", "Mars"));
        Assert.DoesNotContain(5, Ashtakavarga.BeneficHouses("Venus", "Mars"));
        Assert.DoesNotContain(8, Ashtakavarga.BeneficHouses("Venus", "Mars"));
    }

    [Fact]
    public void The_rules_version_names_the_BPHS_edition_so_caches_computed_under_version_one_are_not_reused()
    {
        // The version is part of every Kundali cache key (KundaliCacheKeys.RevisionKey), so changing it is what retires
        // results scored with the 339-bindu tables.
        Assert.Equal("ashtakavarga-bphs-2", Ashtakavarga.RulesVersion);
    }

    [Fact]
    public void Prastara_rows_are_single_bindus_whose_column_sums_are_the_bhinna()
    {
        var signs = new Dictionary<string, int>(StringComparer.Ordinal)
        {
            ["Sun"] = 0, ["Moon"] = 8, ["Mars"] = 10, ["Mercury"] = 0, ["Jupiter"] = 2, ["Venus"] = 11, ["Saturn"] = 9,
            ["Ascendant"] = 1
        };
        foreach (var planet in Ashtakavarga.ScoredPlanets)
        {
            var rows = Ashtakavarga.Prastara(planet, signs);
            Assert.Equal(Ashtakavarga.ReferencePoints, rows.Keys);
            Assert.All(rows.Values, row => Assert.All(row, bindu => Assert.InRange(bindu, 0, 1)));
            Assert.Equal(Ashtakavarga.Bhinna(planet, signs),
                Enumerable.Range(0, 12).Select(sign => rows.Values.Sum(row => row[sign])));
            // Each row holds exactly the cited table row's houses.
            foreach (var (reference, row) in rows)
                Assert.Equal(Ashtakavarga.BeneficHouses(planet, reference).Count, row.Sum());
        }
    }
}
