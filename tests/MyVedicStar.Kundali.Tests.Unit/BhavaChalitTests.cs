using MyVedicStar.Kundali.Calculation;

namespace MyVedicStar.Kundali.Tests.Unit;

/// <summary>Bhava Chalit arcs and drishti on bhava madhya, asserted as rules on a synthetic chart.</summary>
public sealed class BhavaChalitTests
{
    /// <summary>Synthetic chart, Lagna Aries 10 deg.</summary>
    private const double Lagna = 10.0;

    private static readonly Dictionary<string, double> Grahas = new(StringComparer.Ordinal)
    {
        ["Sun"] = 27.0,      // Aries 27: whole-sign house 1, but past the 1st/2nd sandhi at Aries 25 - Chalit bhava 2
        ["Moon"] = 100.0,
        ["Mars"] = 200.0,
        ["Mercury"] = 40.0,
        ["Jupiter"] = 130.0,
        ["Venus"] = 355.0,   // Pisces 25: the 12th bhava runs Pisces 25 to Aries 25 - Chalit bhava 1
        ["Saturn"] = 250.0,
        ["Rahu"] = 300.0,
        ["Ketu"] = 120.0,
    };

    [Fact]
    public void The_first_madhya_is_the_Lagna_and_each_bhava_spans_fifteen_degrees_either_side()
    {
        var bhavas = BhavaChalit.Bhavas(Lagna, Grahas);

        Assert.Equal(12, bhavas.Count);
        for (var index = 0; index < 12; index++)
        {
            var bhava = bhavas[index];
            Assert.Equal(index + 1, bhava.Number);
            Assert.Equal((Lagna + (30.0 * index)) % 360.0, bhava.Mid, 9);
            Assert.Equal((bhava.Mid + 345.0) % 360.0, bhava.Start, 9);
            Assert.Equal((bhava.Mid + 15.0) % 360.0, bhava.End, 9);
            // Contiguous: each bhava ends where the next begins.
            Assert.Equal(bhavas[(index + 1) % 12].Start, bhava.End, 9);
        }
    }

    [Fact]
    public void Every_graha_is_in_exactly_one_bhava_by_longitude()
    {
        var bhavas = BhavaChalit.Bhavas(Lagna, Grahas);

        Assert.Equal(Grahas.Keys.Order(), bhavas.SelectMany(bhava => bhava.Planets).Order());
        Assert.Contains("Sun", bhavas[1].Planets);
        Assert.Contains("Venus", bhavas[0].Planets);
    }

    [Fact]
    public void A_sandhi_belongs_to_the_bhava_it_opens()
    {
        var bhavas = BhavaChalit.Bhavas(Lagna, new Dictionary<string, double> { ["Sun"] = 25.0 });
        Assert.Equal(["Sun"], bhavas[1].Planets);
    }

    [Theory]
    [InlineData("Saturn", 60.0)]   // 3rd from Saturn: special full aspect
    [InlineData("Saturn", 270.0)]  // 10th
    [InlineData("Jupiter", 120.0)] // 5th
    [InlineData("Jupiter", 240.0)] // 9th
    [InlineData("Mars", 90.0)]     // 4th
    [InlineData("Mars", 210.0)]    // 8th
    [InlineData("Sun", 180.0)]     // 7th: every graha's full aspect
    public void Special_and_seventh_aspects_are_full_sixty_virupas_on_the_exact_madhya(string planet, double angle)
    {
        // Place the planet so the 1st madhya (the Lagna) is `angle` degrees ahead of it.
        var longitudes = new Dictionary<string, double>(Grahas) { [planet] = (Lagna - angle + 360.0) % 360.0 };
        var row = BhavaChalit.AspectsOnMadhyas(Lagna, longitudes).Single(aspect => aspect.Planet == planet);
        Assert.Equal(60.0, row.Virupas[0], 9);
    }

    [Fact]
    public void Drishti_is_reported_for_the_seven_grahas_only_and_needs_all_of_them()
    {
        var rows = BhavaChalit.AspectsOnMadhyas(Lagna, Grahas);
        Assert.Equal(BhavaChalit.AspectingPlanets, rows.Select(row => row.Planet));
        Assert.All(rows, row => Assert.All(row.Virupas, value => Assert.InRange(value, 0.0, 60.0)));

        var missing = new Dictionary<string, double>(Grahas);
        missing.Remove("Mercury");
        Assert.Throws<ArgumentException>(() => BhavaChalit.AspectsOnMadhyas(Lagna, missing));
    }

    [Fact]
    public void The_madhyas_are_the_ones_Bhava_Bala_scores_drishti_on()
    {
        // Same frame as Bhava Bala: summing this table by BPHS 27.29's weights reproduces Bhava Drishti Bala.
        var rows = BhavaChalit.AspectsOnMadhyas(Lagna, Grahas);
        for (var index = 0; index < 12; index++)
        {
            var expected = BhavaBala.Drishti((Lagna + (30.0 * index)) % 360.0, Grahas);
            var summed = rows.Sum(row => (row.IsBenefic ? 1.0 : -1.0)
                * (row.Planet is "Jupiter" or "Mercury" ? 1.0 : 0.25) * row.Virupas[index]);
            Assert.Equal(expected, summed, 9);
        }
    }
}
