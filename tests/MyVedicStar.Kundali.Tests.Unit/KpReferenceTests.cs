using MyVedicStar.Kundali.Calculation;
using Xunit;

namespace MyVedicStar.Kundali.Tests.Unit;

/// <summary>
/// The KP foundations against independent references: Placidus cusps and the KP ayanamsa against Swiss Ephemeris 3.02
/// (<c>swetest -house&lt;lon&gt;,&lt;lat&gt;,P</c> and <c>swetest -ay5</c>, run on astro.com's public swetest page,
/// 2026-12-22), and the sub-lord table against the structure of the standard 249-sub table in K. S. Krishnamurti,
/// <i>KP Reader I</i>.
/// </summary>
public sealed class KpReferenceTests
{
    /// <summary>One swetest house run: instant, place, its ARMC and true obliquity, and the twelve tropical cusps.</summary>
    public sealed record PlacidusCase(string Label, double JulianDayUt, double Latitude, double Longitude,
        double Armc, double TrueObliquity, double[] Cusps);

    private static readonly PlacidusCase[] Cases =
    [
        new("1.1.2000", 2451545.000000000, 51.500000, -0.116700, 280.340372444, 23.437676722, [24.031894167, 61.019973944, 81.918909556, 99.503461611, 118.928292111, 147.507098417, 204.031894167, 241.019973944, 261.918909556, 279.503461611, 298.928292111, 327.507098417]),
        new("1.7.2026", 2461222.875000000, 1.352100, 103.819800, 158.254560361, 23.437922972, [249.390484833, 277.225418556, 305.732194028, 336.503644778, 8.954894889, 40.429992333, 69.390484833, 97.225418556, 125.732194028, 156.503644778, 188.954894889, 220.429992333]),
        new("10.3.2020", 2458919.250000000, 40.712800, -74.006000, 4.860476639, 23.436658917, [112.856197806, 132.584126944, 155.794258056, 185.295137611, 221.866262056, 260.063590667, 292.856197806, 312.584126944, 335.794258056, 5.295137611, 41.866262056, 80.063590667]),
        new("12.12.1975", 2442759.083333333, 59.910000, 10.750000, 301.398304444, 23.440647639, [79.494715528, 93.309807917, 105.355616778, 119.248408806, 139.916581833, 183.040164083, 259.494715528, 273.309807917, 285.355616778, 299.248408806, 319.916581833, 3.040164083]),
        new("15.8.1947", 2432412.500000000, 28.613900, 77.209000, 39.768210389, 23.447469333, [136.285733528, 161.022330833, 189.856535583, 222.212288111, 255.404121028, 286.987208917, 316.285733528, 341.022330833, 9.856535583, 42.212288111, 75.404121028, 106.987208917]),
        new("21.6.1985", 2446237.625000000, 13.082700, 80.270700, 34.528091972, 23.442768639, [126.628350389, 154.207122667, 184.773484833, 216.866286556, 248.056760861, 277.662726333, 306.628350389, 334.207122667, 4.773484833, 36.866286556, 68.056760861, 97.662726333]),
        new("29.2.1964", 2438454.750000000, 19.076000, 72.877700, 320.963886139, 23.443752056, [60.456678583, 86.975586361, 111.839078806, 138.530279583, 169.652807500, 205.065641167, 240.456678583, 266.975586361, 291.839078806, 318.530279583, 349.652807500, 25.065641167]),
        new("5.11.1969", 2440531.416666667, -33.868800, 151.209300, 166.161069222, 23.445724861, [272.806870472, 294.343314444, 317.323908444, 344.969848306, 19.362015222, 57.673701278, 92.806870472, 114.343314444, 137.323908444, 164.969848306, 199.362015222, 237.673701278]),
    ];

    // Declared after Cases: static fields initialise in order.
    public static readonly TheoryData<string> Labels =
        new(Cases.Select(c => c.Label));

    private static double ResidualArcseconds(double a, double b) =>
        Math.Abs(KundaliEngine.Normalize(a - b + 180.0) - 180.0) * 3600.0;

    [Theory, MemberData(nameof(Labels))]
    public void Placidus_geometry_reproduces_swiss_ephemeris_from_its_own_armc(string label)
    {
        var reference = Cases.Single(c => c.Label == label);
        var cusps = Placidus.CuspsFromRamc(reference.Armc, reference.TrueObliquity, reference.Latitude);

        for (var house = 0; house < 12; house++)
            Assert.True(ResidualArcseconds(cusps[house], reference.Cusps[house]) < 0.05,
                $"{label} cusp {house + 1}: {cusps[house]:F6} vs {reference.Cusps[house]:F6}");
    }

    [Theory, MemberData(nameof(Labels))]
    public void Placidus_cusps_from_the_instant_match_swiss_ephemeris_within_one_arcsecond(string label)
    {
        var reference = Cases.Single(c => c.Label == label);
        var cusps = Placidus.TropicalCusps(reference.JulianDayUt, reference.Latitude, reference.Longitude);

        for (var house = 0; house < 12; house++)
            Assert.True(ResidualArcseconds(cusps[house], reference.Cusps[house]) < 1.0,
                $"{label} cusp {house + 1}: {cusps[house]:F6} vs {reference.Cusps[house]:F6}");
    }

    [Fact]
    public void Placidus_cusp_one_is_the_engine_ascendant()
    {
        foreach (var reference in Cases)
        {
            var cusps = Placidus.TropicalCusps(reference.JulianDayUt, reference.Latitude, reference.Longitude);
            var ascendant = AscendantCalculator.TropicalLongitude(reference.JulianDayUt, reference.Latitude,
                reference.Longitude);
            Assert.True(ResidualArcseconds(cusps[0], ascendant) < 1e-6, reference.Label);
        }
    }

    [Fact]
    public void Placidus_refuses_the_polar_band() =>
        Assert.Throws<ArgumentOutOfRangeException>(() => Placidus.CuspsFromRamc(10, 23.44, 67.0));

    /// <summary>Swiss Ephemeris prints the true ayanamsa; the mean value is that minus the nutation in longitude it
    /// prints on the line above (both quoted here as printed).</summary>
    [Theory]
    [InlineData(2415020.5, 22, 22, 6.6747, 17.4335)]
    [InlineData(2433282.5, 23, 3, 39.4387, -3.3032)]
    [InlineData(2442413.5, 23, 24, 56.5394, 16.8398)]
    [InlineData(2451544.5, 23, 45, 22.8642, -13.9311)]
    [InlineData(2461396.5, 24, 8, 23.0661, 9.7576)]
    public void Kp_ayanamsa_matches_swiss_ephemeris_krishnamurti(double julianDayUt, int degrees, int minutes,
        double seconds, double nutationArcseconds)
    {
        var mean = degrees + (minutes / 60.0) + ((seconds - nutationArcseconds) / 3600.0);
        Assert.True(Math.Abs(KpAyanamsa.Degrees(julianDayUt) - mean) * 3600.0 < 2.0,
            $"KP ayanamsa {KpAyanamsa.Degrees(julianDayUt):F6} vs {mean:F6}");
    }

    [Fact]
    public void Sub_table_has_the_standard_249_rows_covering_the_circle_without_gaps()
    {
        var rows = KpSubLordTable.Rows;
        Assert.Equal(249, rows.Count);
        Assert.Equal(0, rows[0].StartArcseconds);
        Assert.Equal(1_296_000, rows[^1].EndArcseconds);
        for (var index = 1; index < rows.Count; index++)
        {
            Assert.Equal(rows[index - 1].EndArcseconds, rows[index].StartArcseconds);
            Assert.Equal(index + 1, rows[index].Number);
        }
    }

    /// <summary>Landmark rows of the published table (KP Reader I): the first and last subs, and a sign-boundary
    /// split (Krittika's Rahu sub, rows 22-23).</summary>
    [Theory]
    [InlineData(1, "0:00:00", "0:46:40", "Mars", "Ketu", "Ketu")]
    [InlineData(2, "0:46:40", "3:00:00", "Mars", "Ketu", "Venus")]
    [InlineData(9, "11:26:40", "13:20:00", "Mars", "Ketu", "Mercury")]
    [InlineData(22, "29:13:20", "30:00:00", "Mars", "Sun", "Rahu")]
    [InlineData(23, "30:00:00", "31:13:20", "Venus", "Sun", "Rahu")]
    [InlineData(249, "357:53:20", "360:00:00", "Jupiter", "Mercury", "Saturn")]
    public void Sub_table_landmark_rows_match_the_published_table(int number, string start, string end,
        string signLord, string starLord, string subLord)
    {
        var row = KpSubLordTable.Rows[number - 1];
        Assert.Equal(Arcseconds(start), row.StartArcseconds);
        Assert.Equal(Arcseconds(end), row.EndArcseconds);
        Assert.Equal((signLord, starLord, subLord), (row.SignLord, row.StarLord, row.SubLord));
    }

    [Fact]
    public void Exactly_six_sign_boundaries_split_a_sub()
    {
        var splits = KpSubLordTable.Rows.Zip(KpSubLordTable.Rows.Skip(1))
            .Where(pair => pair.First.SubLord == pair.Second.SubLord && pair.First.StarLord == pair.Second.StarLord)
            .Select(pair => pair.Second.StartArcseconds / 3600)
            .ToArray();
        Assert.Equal([30, 90, 150, 210, 270, 330], splits);
    }

    [Fact]
    public void Lords_of_a_longitude_agree_with_the_table_row_and_subdivide_it()
    {
        foreach (var row in KpSubLordTable.Rows)
        {
            var middle = (row.StartArcseconds + row.EndArcseconds) / 2.0 / 3600.0;
            var lords = KpSubLordTable.LordsOf(middle);
            Assert.Equal((row.SignLord, row.StarLord, row.SubLord), (lords.SignLord, lords.StarLord, lords.SubLord));
            Assert.Equal(row.Number, KpSubLordTable.SubNumberOf(middle));
            // The first sub-sub of any sub is the sub lord itself (the second half of a split sub starts mid-sub).
            var continuesSplit = row.Number > 1 && KpSubLordTable.Rows[row.Number - 2] is var previous
                                 && previous.SubLord == row.SubLord && previous.StarLord == row.StarLord;
            if (!continuesSplit)
                Assert.Equal(row.SubLord, KpSubLordTable.LordsOf(row.StartArcseconds / 3600.0 + 1e-7).SubSubLord);
        }
    }

    [Fact]
    public void Sub_sub_spans_follow_vimshottari_proportions()
    {
        // Ashwini Ketu sub (0°00'00"-0°46'40", 2800"): Ketu 163.33", Venus 466.67", Sun 140", ...
        Assert.Equal("Ketu", KpSubLordTable.LordsOf(163.0 / 3600.0).SubSubLord);
        Assert.Equal("Venus", KpSubLordTable.LordsOf(164.0 / 3600.0).SubSubLord);
        Assert.Equal("Venus", KpSubLordTable.LordsOf(629.0 / 3600.0).SubSubLord);
        Assert.Equal("Sun", KpSubLordTable.LordsOf(631.0 / 3600.0).SubSubLord);
        Assert.Equal("Mercury", KpSubLordTable.LordsOf(2799.0 / 3600.0).SubSubLord);
    }

    [Fact]
    public void House_occupancy_and_four_level_significators_follow_kp()
    {
        // Equal 30° cusps from 0° Aries make the bookkeeping visible: house n spans sign n.
        var cusps = Enumerable.Range(0, 12).Select(index => index * 30.0 + 0.5).ToArray();
        var chart = KpChartBuilder.Build(23.7, cusps,
        [
            ("Sun", 10.0, false), // Aries, Ashwini (Ketu) -> house 1
            ("Ketu", 200.0, true), // Libra, Vishakha (Jupiter) -> house 7
            ("Jupiter", 95.0, false), // Cancer, Pushya (Saturn) -> house 4
            ("Saturn", 35.0, false), // Taurus, Krittika (Sun) -> house 2
        ]);

        var first = chart.HouseSignificators[0];
        Assert.Equal(["Sun"], first.Level2);
        // Saturn is in the Sun's star (Krittika), so it signifies house 1 at level 1.
        Assert.Equal(["Saturn"], first.Level1);
        Assert.Equal(["Mars"], first.Level4);

        var sun = chart.PlanetSignificators.Single(planet => planet.Planet == "Sun");
        Assert.Equal("Ketu", sun.StarLord);
        Assert.Equal([7], sun.Level1); // Ketu occupies house 7
        Assert.Equal([1], sun.Level2);
        Assert.Equal(Array.Empty<int>(), sun.Level3); // Ketu owns nothing
        Assert.Equal([5], sun.Level4); // the Sun owns Leo, cusp 5

        var saturn = chart.PlanetSignificators.Single(planet => planet.Planet == "Saturn");
        Assert.Equal("Sun", saturn.StarLord);
        Assert.Equal([1], saturn.Level1);
        Assert.Equal([5], saturn.Level3);
        Assert.Equal([10, 11], saturn.Level4);

        var fifth = chart.HouseSignificators[4];
        Assert.Equal(["Sun"], fifth.Level4);
        Assert.Equal(["Saturn"], fifth.Level3);
    }

    private static int Arcseconds(string dms)
    {
        var parts = dms.Split(':').Select(int.Parse).ToArray();
        return (parts[0] * 3600) + (parts[1] * 60) + parts[2];
    }
}
