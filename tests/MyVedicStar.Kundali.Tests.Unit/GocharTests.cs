using MyVedicStar.Kundali.Calculation;

namespace MyVedicStar.Kundali.Tests.Unit;

/// <summary>Gochar placement, Tarabala and Chandrabala rules (synthetic longitudes).</summary>
public sealed class GocharTests
{
    private const double Nakshatra = 360.0 / 27.0;

    [Theory]
    [InlineData(0, 1, "Janma", "mixed")]
    [InlineData(1, 2, "Sampat", "favourable")]
    [InlineData(2, 3, "Vipat", "unfavourable")]
    [InlineData(4, 5, "Pratyak", "unfavourable")]
    [InlineData(6, 7, "Naidhana", "unfavourable")]
    [InlineData(8, 9, "Parama Mitra", "favourable")]
    [InlineData(9, 1, "Janma", "mixed")] // the count repeats in nines
    [InlineData(26, 9, "Parama Mitra", "favourable")]
    public void Tara_counts_inclusively_from_the_janma_nakshatra(int ahead, int position, string name, string quality)
    {
        var natal = 3 * Nakshatra + 1.0; // Rohini
        var tara = Gochar.Tara(natal, natal + (ahead * Nakshatra));
        Assert.Equal(3, tara.JanmaNakshatra);
        Assert.Equal(position, tara.Position);
        Assert.Equal(name, tara.Name);
        Assert.Equal(quality, tara.Quality);
    }

    [Theory]
    [InlineData(1, true)]
    [InlineData(2, false)]
    [InlineData(3, true)]
    [InlineData(6, true)]
    [InlineData(7, true)]
    [InlineData(8, false)]
    [InlineData(10, true)]
    [InlineData(11, true)]
    [InlineData(12, false)]
    public void Chandrabala_is_favourable_in_houses_1_3_6_7_10_11_from_the_natal_moon(int house, bool favourable)
    {
        var natalMoon = 100.0; // Cancer
        var result = Gochar.ChandraBala(natalMoon, 95.0 + ((house - 1) * 30.0));
        Assert.Equal(house, result.HouseFromMoon);
        Assert.Equal(favourable, result.Favourable);
    }

    [Fact]
    public void A_placement_reads_nakshatra_pada_and_whole_sign_houses()
    {
        // 45 degrees: Taurus, Rohini (40-53.33), pada 2 (43.33-46.67).
        var placed = Gochar.Place("Jupiter", 45.0, isRetrograde: true, natalAscendantLongitude: 350.0,
            natalMoonLongitude: 200.0);
        Assert.Equal(1, placed.Sign);
        Assert.Equal(3, placed.Nakshatra);
        Assert.Equal(2, placed.Pada);
        Assert.Equal(3, placed.HouseFromLagna); // Pisces lagna -> Taurus is the 3rd
        Assert.Equal(8, placed.HouseFromMoon); // Libra moon -> Taurus is the 8th
        Assert.True(placed.IsRetrograde);

        Assert.Null(Gochar.Place("Sun", 45.0, false, null, 200.0).HouseFromLagna);
    }
}
