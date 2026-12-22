using MyVedicStar.Kundali.Calculation;

namespace MyVedicStar.Kundali.Tests.Unit;

/// <summary>
/// The full Shadbala breakdown: sub-parts per component, Ishta/Kashta Phala (BPHS ch. 28) and relative ranks, checked
/// on B.V. Raman's published chart (<see cref="ShadbalaPublishedExampleTests"/>).
/// </summary>
public sealed class ShadbalaBreakdownTests
{
    private static Shadbala.Result Raman() => Shadbala.Compute(ShadbalaPublishedExampleTests.RamanChart());

    [Fact]
    public void Every_component_discloses_sub_parts_that_sum_to_its_value()
    {
        foreach (var planet in Raman().Planets)
        {
            foreach (var component in planet.Components)
            {
                Assert.Equal(component.Rupas * Shadbala.VirupasPerRupa, component.Parts.Sum(part => part.Virupas), 9);
            }
        }
    }

    [Fact]
    public void Sthana_and_Kala_carry_the_classical_sub_parts_in_order()
    {
        var mars = Raman().Planets.Single(planet => planet.Planet == "Mars");
        Assert.Equal(["Uchcha", "Saptavargaja", "Ojayugma", "Kendradi", "Drekkana"],
            mars.Components.Single(c => c.Component == "Sthana").Parts.Select(part => part.Name));
        Assert.Equal(["Natonnata", "Paksha", "Tribhaga", "Abda", "Masa", "Vara", "Hora", "Ayana", "Yuddha"],
            mars.Components.Single(c => c.Component == "Kala").Parts.Select(part => part.Name));

        // The luminaries never fight a planetary war (BPHS 27.20), so they carry no Yuddha entry at all.
        var sun = Raman().Planets.Single(planet => planet.Planet == "Sun");
        Assert.DoesNotContain(sun.Components.Single(c => c.Component == "Kala").Parts, part => part.Name == "Yuddha");
    }

    [Fact]
    public void Ishta_and_Kashta_follow_the_square_root_rule()
    {
        foreach (var planet in Raman().Planets)
        {
            var uchcha = planet.Components.Single(c => c.Component == "Sthana").Parts.Single(p => p.Name == "Uchcha")
                .Virupas;
            var chesta = planet.Components.Single(c => c.Component == "Chesta").Rupas * Shadbala.VirupasPerRupa;
            Assert.Equal(Math.Sqrt(uchcha * chesta), planet.IshtaPhala!.Value, 9);
            Assert.Equal(Math.Sqrt((60 - uchcha) * (60 - chesta)), planet.KashtaPhala!.Value, 9);
            Assert.InRange(planet.IshtaPhala.Value, 0, 60);
            Assert.InRange(planet.KashtaPhala.Value, 0, 60);
        }
    }

    [Theory]
    [InlineData(40, 30, 34.641016)] // sqrt(1200)
    [InlineData(60, 60, 60)]
    [InlineData(0, 45, 0)]
    [InlineData(70, 30, 42.426407)] // inputs are clamped to the 0-60 range the Balas are defined over
    public void Ishta_formula(double uchcha, double chesta, double expected) =>
        Assert.Equal(expected, IshtaKashta.Ishta(uchcha, chesta), 5);

    [Fact]
    public void Ranks_order_planets_by_ratio_to_required_rupas_when_complete()
    {
        var result = Raman();
        Assert.True(result.IsComplete);
        var byRank = result.Planets.OrderBy(planet => planet.Rank).ToArray();
        Assert.Equal(Enumerable.Range(1, 7), byRank.Select(planet => planet.Rank!.Value));
        for (var i = 1; i < byRank.Length; i++)
            Assert.True(byRank[i - 1].RatioToThreshold >= byRank[i].RatioToThreshold);
    }

    [Fact]
    public void Partial_charts_are_not_ranked_and_have_no_phala()
    {
        var result = Shadbala.Compute(ShadbalaPublishedExampleTests.RamanChart().LongitudeByPlanet);
        Assert.All(result.Planets, planet =>
        {
            Assert.Null(planet.Rank);
            Assert.Null(planet.IshtaPhala);
            Assert.Null(planet.KashtaPhala);
        });
    }

    [Fact]
    public void Bhava_bala_ranks_all_twelve_houses_by_total()
    {
        var chart = ShadbalaPublishedExampleTests.RamanChart(sripati: false);
        var bhava = BhavaBala.Compute(chart, Shadbala.Compute(chart));
        Assert.Equal(12, bhava.Houses.Count);
        var ordered = bhava.Houses.OrderBy(house => house.Rank).ToArray();
        Assert.Equal(1, ordered[0].Rank);
        for (var i = 1; i < ordered.Length; i++)
            Assert.True(ordered[i - 1].TotalRupas >= ordered[i].TotalRupas);
    }
}
