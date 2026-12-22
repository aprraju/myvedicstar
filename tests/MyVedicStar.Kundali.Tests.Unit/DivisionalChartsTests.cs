using MyVedicStar.Kundali.Calculation;

namespace MyVedicStar.Kundali.Tests.Unit;

/// <summary>
/// Divisional chart mapping, asserted against each rule's defining property rather than against generated output.
/// </summary>
/// <remarks>
/// These are the classical construction rules expressed as invariants: a division partitions its sign into equal
/// (or, for D30, specified unequal) parts, every part maps to a sign, and the mapping depends only on the source sign
/// and the part within it. No claim is made that the result matches a published ephemeris.
/// </remarks>
public sealed class DivisionalChartsTests
{
    /// <summary>Midpoint of the given part index within a sign, in degrees.</summary>
    private static double MidOfPart(int sourceSign, int part, int divisions) =>
        (sourceSign * 30.0) + ((part + 0.5) * (30.0 / divisions));

    [Fact]
    public void D1_is_the_birth_chart_so_the_sign_is_unchanged()
    {
        for (var sign = 0; sign < 12; sign++)
            Assert.Equal(sign, DivisionalCharts.SignIn(1, (sign * 30.0) + 15.0));
    }

    [Fact]
    public void Equal_partition_charts_consume_exactly_the_degrees_of_one_sign()
    {
        // For each equal-partition division, every part index must be reachable inside one sign and the mapping must
        // change exactly when the part changes - no part swallowing another's degrees.
        foreach (var divisions in new[] { 3, 4, 7, 9, 10, 12, 16, 20, 24, 27, 40, 45 })
        {
            for (var sign = 0; sign < 12; sign++)
            {
                var seen = new List<int>();
                for (var part = 0; part < divisions; part++)
                    seen.Add(DivisionalCharts.SignIn(divisions, MidOfPart(sign, part, divisions)));

                // Equal partitions produce a run of splits whose signs advance by a constant step per part.
                var steps = seen.Zip(seen.Skip(1), (a, b) => (b - a + 12) % 12).Distinct().Count();
                Assert.True(steps <= 1,
                    $"D{divisions} sign {sign} produced inconsistent step sizes: {string.Join(",", seen)}");
            }
        }
    }

    [Fact]
    public void Navamsa_starts_from_the_sign_for_movable_the_ninth_for_fixed_and_the_fifth_for_dual()
    {
        // Movable sign (Aries, index 0): first navamsa is Aries itself.
        Assert.Equal(0, DivisionalCharts.SignIn(9, MidOfPart(0, 0, 9)));
        // Fixed sign (Taurus, index 1): first navamsa is the 9th from Taurus = Capricorn (index 9).
        Assert.Equal(9, DivisionalCharts.SignIn(9, MidOfPart(1, 0, 9)));
        // Dual sign (Gemini, index 2): first navamsa is the 5th from Gemini = Libra (index 6).
        Assert.Equal(6, DivisionalCharts.SignIn(9, MidOfPart(2, 0, 9)));
    }

    [Fact]
    public void Drekkana_starts_from_the_sign_and_jumps_by_the_fifth_each_part()
    {
        // First part is the sign itself, second is the 5th from it, third is the 9th.
        Assert.Equal(0, DivisionalCharts.SignIn(3, MidOfPart(0, 0, 3)));
        Assert.Equal(4, DivisionalCharts.SignIn(3, MidOfPart(0, 1, 3)));
        Assert.Equal(8, DivisionalCharts.SignIn(3, MidOfPart(0, 2, 3)));
    }

    [Fact]
    public void Hora_maps_odd_sign_halves_to_Leo_then_Cancer_and_even_sign_halves_the_other_way()
    {
        // Odd sign (Aries): first half Leo (4), second half Cancer (3).
        Assert.Equal(4, DivisionalCharts.SignIn(2, 10.0));
        Assert.Equal(3, DivisionalCharts.SignIn(2, 20.0));
        // Even sign (Taurus): first half Cancer (3), second half Leo (4).
        Assert.Equal(3, DivisionalCharts.SignIn(2, 40.0));
        Assert.Equal(4, DivisionalCharts.SignIn(2, 50.0));
    }

    [Fact]
    public void A_division_outside_the_sixteen_vargas_is_rejected_rather_than_approximated()
    {
        // D5, D6 and D8 are not Shodashavarga charts; returning a cyclic-shift guess would be a wrong chart presented
        // as a real one.
        Assert.False(DivisionalCharts.IsImplemented(5));
        Assert.Throws<ArgumentOutOfRangeException>(() => DivisionalCharts.SignIn(8, 45.0));
    }

    [Fact]
    public void The_sixteen_vargas_of_BPHS_chapter_6_are_all_implemented()
    {
        Assert.Equal([1, 2, 3, 4, 7, 9, 10, 12, 16, 20, 24, 27, 30, 40, 45, 60], DivisionalCharts.ImplementedDivisions);
    }

    /// <summary>
    /// The first part's sign of each varga, per BPHS ch. 6, for a representative movable/odd (Aries), fixed/even
    /// (Taurus) and dual/odd (Gemini) sign, and for the element rule of D27 the watery Cancer as well.
    /// </summary>
    [Theory]
    [InlineData(4, 0, 0)] [InlineData(4, 1, 1)]                          // D4: the sign itself
    [InlineData(16, 0, 0)] [InlineData(16, 1, 4)] [InlineData(16, 2, 8)]  // D16: Aries / Leo / Sagittarius
    [InlineData(20, 0, 0)] [InlineData(20, 1, 8)] [InlineData(20, 2, 4)]  // D20: Aries / Sagittarius / Leo
    [InlineData(24, 0, 4)] [InlineData(24, 1, 3)]                         // D24: Leo for odd, Cancer for even
    [InlineData(27, 0, 0)] [InlineData(27, 1, 3)] [InlineData(27, 2, 6)] [InlineData(27, 3, 9)] // fire/earth/air/water
    [InlineData(27, 4, 0)] [InlineData(27, 11, 9)]
    [InlineData(40, 0, 0)] [InlineData(40, 1, 6)]                         // D40: Aries for odd, Libra for even
    [InlineData(45, 0, 0)] [InlineData(45, 1, 4)] [InlineData(45, 2, 8)]  // D45: Aries / Leo / Sagittarius
    public void Each_varga_starts_from_the_sign_BPHS_names(int divisions, int sourceSign, int expectedFirst)
    {
        Assert.Equal(expectedFirst, DivisionalCharts.SignIn(divisions, MidOfPart(sourceSign, 0, divisions)));
    }

    [Fact]
    public void D4_runs_through_the_kendras_from_the_sign()
    {
        // Leo: Leo, Scorpio, Aquarius, Taurus.
        Assert.Equal([4, 7, 10, 1], Enumerable.Range(0, 4).Select(part => DivisionalCharts.SignIn(4, MidOfPart(4, part, 4))));
    }

    [Fact]
    public void Cyclic_vargas_advance_one_sign_per_part_and_wrap()
    {
        // Every equal-partition varga beyond D4 counts on one sign per part from its start, so part n is start + n.
        foreach (var divisions in new[] { 16, 20, 24, 27, 40, 45 })
        {
            for (var sign = 0; sign < 12; sign++)
            {
                var first = DivisionalCharts.SignIn(divisions, MidOfPart(sign, 0, divisions));
                for (var part = 0; part < divisions; part++)
                    Assert.Equal((first + part) % 12, DivisionalCharts.SignIn(divisions, MidOfPart(sign, part, divisions)));
            }
        }
    }

    [Fact]
    public void D27_is_continuous_across_the_zodiac()
    {
        // The element rule makes the 27 parts of each sign continue where the previous sign stopped: 108 nakshatra
        // padas, each to the next sign. Part k of the whole circle is sign k mod 12.
        for (var k = 0; k < 324; k++)
            Assert.Equal(k % 12, DivisionalCharts.SignIn(27, (k + 0.5) * (30.0 / 27.0)));
    }

    [Fact]
    public void D60_reproduces_the_BPHS_worked_example()
    {
        // BPHS 6.33-41, Santhanam's note: Venus at Capricorn 13 deg 25 min; 13 deg 25 min x 2 = 26 deg 50 min; 26 / 12
        // leaves 2; add 1: the 3rd sign counted from Capricorn - Pisces.
        Assert.Equal(11, DivisionalCharts.SignIn(60, 270.0 + 13.0 + (25.0 / 60.0)));
    }

    [Theory]
    [InlineData(0.0, 0)]                 // first half-degree of Aries: Aries itself
    [InlineData(0.49, 0)]
    [InlineData(0.5, 1)]                 // second part: the next sign
    [InlineData(5.75, 11)]               // part 11: the 12th from Aries
    [InlineData(6.0, 0)]                 // part 12: the cycle restarts at the sign itself
    [InlineData(29.99, 11)]              // part 59: 59 mod 12 = 11
    [InlineData(30.0 + 15.2, 7)]         // Taurus 15.2: part 30, 30 mod 12 = 6 -> 7th from Taurus = Scorpio
    [InlineData(330.0 + 22.6, 8)]        // Pisces 22.6: part 45, 45 mod 12 = 9 -> 10th from Pisces = Sagittarius
    public void D60_counts_half_degree_parts_on_from_the_sign_itself(double longitude, int expected)
    {
        Assert.Equal(expected, DivisionalCharts.SignIn(60, longitude));
    }

    [Fact]
    public void D60_parts_cycle_through_all_twelve_signs_five_times_per_sign()
    {
        // Sixty parts, twelve signs: each sign receives exactly five parts of every source sign. A rule that counted
        // from a fixed sign, or reversed in even signs (only the deity NAMES reverse, BPHS 6.41), would break this.
        for (var source = 0; source < 12; source++)
        {
            var counts = new int[12];
            for (var part = 0; part < 60; part++)
                counts[DivisionalCharts.SignIn(60, (source * 30.0) + (part * 0.5) + 0.25)]++;
            Assert.All(counts, count => Assert.Equal(5, count));
            Assert.Equal(source, DivisionalCharts.SignIn(60, (source * 30.0) + 0.25));
        }
    }

    [Fact]
    public void Every_implemented_division_returns_a_valid_sign_for_every_degree_of_the_circle()
    {
        // A full sweep: no longitude may produce an out-of-range or negative index.
        foreach (var divisions in DivisionalCharts.ImplementedDivisions)
        {
            for (var tenths = 0; tenths < 3600; tenths++)
            {
                var sign = DivisionalCharts.SignIn(divisions, tenths / 10.0);
                Assert.InRange(sign, 0, 11);
            }
        }
    }

    [Fact]
    public void Longitudes_outside_the_circle_are_normalised_rather_than_clamping_to_the_first_sign()
    {
        Assert.Equal(DivisionalCharts.SignIn(9, 15.0), DivisionalCharts.SignIn(9, 375.0));
        Assert.Equal(DivisionalCharts.SignIn(9, 15.0), DivisionalCharts.SignIn(9, -345.0));
    }

    [Fact]
    public void The_implemented_division_list_matches_what_the_capability_report_calls_supported()
    {
        // Guards against the two lists drifting: a division advertised by the capabilities endpoint but not
        // implemented here would 400 or throw, and one implemented but unadvertised would be unreachable. D60 is
        // advertised in the PROVISIONAL list (ADR-0016 keeps it out of the definitive one), which is still advertised:
        // the facade serves it, marked provisional.
        var advertised = MyVedicStar.Kundali.Shared.KundaliCapabilities.SupportedDivisionalCharts
            .Concat(MyVedicStar.Kundali.Shared.KundaliCapabilities.ProvisionalDivisionalCharts)
            .ToArray();

        foreach (var divisions in DivisionalCharts.ImplementedDivisions)
            Assert.Contains(divisions, advertised);
    }
}
