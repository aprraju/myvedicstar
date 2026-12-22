using MyVedicStar.Kundali.Calculation;

namespace MyVedicStar.Kundali.Tests.Unit;

/// <summary>Bhava Bala (BPHS ch. 27 vv. 26-29) over real Shadbala results.</summary>
public sealed class BhavaBalaTests
{
    private static readonly ShadbalaChart Raman = ShadbalaPublishedExampleTests.RamanChart(sripati: false);

    [Fact]
    public void A_complete_chart_has_twelve_houses_each_the_sum_of_its_three_components()
    {
        var result = BhavaBala.Compute(Raman, Shadbala.Compute(Raman));

        Assert.Empty(result.Gaps);
        Assert.Equal(Enumerable.Range(1, 12), result.Houses.Select(house => house.Number));
        foreach (var house in result.Houses)
        {
            Assert.Equal(BhavaBala.Components, house.Components.Keys);
            Assert.Equal(house.Components.Values.Sum(), house.TotalRupas, 10);
            Assert.InRange(house.Components["Dig"], 0.0, 1.0);
        }
    }

    [Fact]
    public void Adhipati_is_the_lords_shadbala_total()
    {
        // Raman's ascendant is Capricorn (297 degrees): house 1 is Saturn's, house 4 (Aries) is Mars's.
        var shadbala = Shadbala.Compute(Raman);
        var result = BhavaBala.Compute(Raman, shadbala);
        double Total(string planet) => shadbala.Planets.Single(strength => strength.Planet == planet).TotalRupas;

        Assert.Equal(9, result.Houses[0].Sign);
        Assert.Equal(Total("Saturn"), result.Houses[0].Components["Adhipati"], 10);
        Assert.Equal(Total("Mars"), result.Houses[3].Components["Adhipati"], 10);
        Assert.Equal(Total("Saturn"), result.Houses[1].Components["Adhipati"], 10);   // Aquarius
    }

    [Theory]
    [InlineData(2, 1, 60.0)]    // Gemini rising: a human sign is strong in the 1st
    [InlineData(2, 7, 0.0)]     // Gemini in the 7th: measured from the 7th, so zero
    [InlineData(0, 10, 60.0)]   // Aries in the 10th: quadruped, strong in the 10th
    [InlineData(0, 4, 0.0)]
    [InlineData(3, 7, 60.0)]    // Cancer in the 7th (BPHS groups it with Scorpio)
    [InlineData(11, 4, 60.0)]   // Pisces in the 4th: watery, strong in the 4th
    [InlineData(1, 1, 30.0)]    // Taurus rising: 90 degrees from the 4th
    public void Bhava_dig_follows_the_bphs_sign_groups(int sign, int house, double expected)
    {
        // Equal houses with the ascendant at 10 degrees of the sign that puts `sign` in `house`.
        var ascendant = ((((sign - (house - 1)) % 12) + 12) % 12 * 30.0) + 10.0;
        var madhyas = Enumerable.Range(0, 12).Select(index => (ascendant + (30.0 * index)) % 360.0).ToArray();

        Assert.Equal(expected, BhavaBala.Dig(house - 1, madhyas), 10);
    }

    [Fact]
    public void Jupiter_and_mercury_give_their_full_drishti_others_a_quarter()
    {
        var longitudes = new Dictionary<string, double>(Raman.LongitudeByPlanet, StringComparer.Ordinal);
        var withAll = BhavaBala.Drishti(10.0, longitudes);

        // Move Jupiter 180 degrees from the madhya: its full aspect (60) is added, not a quarter of it.
        longitudes["Jupiter"] = 190.0;
        var withJupiterOpposite = BhavaBala.Drishti(10.0, longitudes);
        longitudes["Jupiter"] = 10.0;   // conjunct: no drishti
        var withJupiterConjunct = BhavaBala.Drishti(10.0, longitudes);

        Assert.Equal(60.0, withJupiterOpposite - withJupiterConjunct, 10);
        Assert.NotEqual(withAll, withJupiterOpposite);
    }

    [Fact]
    public void Without_the_ascendant_every_house_is_withheld_with_its_reason()
    {
        var chart = Raman with
        {
            AscendantLongitude = null, AscendantWithheldReason = KundaliCalculationReasons.UnvalidatedReference
        };
        var result = BhavaBala.Compute(chart, Shadbala.Compute(chart));

        Assert.Empty(result.Houses);
        var gap = Assert.Single(result.Gaps);
        Assert.Equal((nameof(BhavaBala), KundaliCalculationReasons.UnvalidatedReference), (gap.Path, gap.Reason));
    }

    [Fact]
    public void A_house_whose_lord_is_at_war_is_withheld_never_summed_from_a_partial_total()
    {
        // Venus within half a degree of Saturn: both at war, Yuddha withheld. Saturn owns houses 1 and 2 (Capricorn,
        // Aquarius) and Venus 5 and 10 (Taurus, Libra) for this Capricorn ascendant.
        var longitudes = new Dictionary<string, double>(Raman.LongitudeByPlanet, StringComparer.Ordinal)
        {
            ["Venus"] = Raman.LongitudeByPlanet["Saturn"] + 0.5
        };
        var chart = Raman with { LongitudeByPlanet = longitudes };
        var result = BhavaBala.Compute(chart, Shadbala.Compute(chart));

        Assert.Equal([3, 4, 6, 7, 8, 9, 11, 12], result.Houses.Select(house => house.Number));
        Assert.Equal(["BhavaBala/1", "BhavaBala/2", "BhavaBala/5", "BhavaBala/10"], result.Gaps.Select(gap => gap.Path));
        Assert.All(result.Gaps, gap => Assert.Equal(KundaliCalculationReasons.RequiresPlanetaryLatitude, gap.Reason));
    }
}
