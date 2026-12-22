using Microsoft.Extensions.DependencyInjection;
using MyVedicStar.Astronomy.Calculation;
using MyVedicStar.Kundali.Business;
using MyVedicStar.Kundali.Calculation;

namespace MyVedicStar.Kundali.Tests.Unit;

/// <summary>The production composition of the Bala rules (the Integration adapter's, which this project does not
/// reference), over real astronomy services, so facade tests see the values a user sees.</summary>
internal sealed class RealShadbalaRules(IServiceProvider astronomy) : IKundaliShadbalaRules
{
    public string RulesVersion => Shadbala.RulesVersion;
    public string Unit => "rupas";
    public IReadOnlyList<string> ScoredPlanets => Shadbala.ScoredPlanets;
    public IReadOnlyDictionary<string, string> WithheldComponents => Shadbala.WithheldComponents;

    public KundaliBalaComputation Compute(KundaliBalaInput input)
    {
        var birth = input.Birth;
        var moment = ShadbalaMomentCalculator.For(
            new KundaliCalculationRequest(birth.BirthDate, birth.BirthTimeMode, birth.BirthTime, birth.Latitude,
                birth.Longitude, birth.TimezoneId, birth.Ayanamsa),
            astronomy.GetRequiredService<IEphemeris>(), astronomy.GetRequiredService<ISunEventCalculator>(),
            astronomy.GetRequiredService<IAyanamsa>());
        return Of(new ShadbalaChart(input.LongitudeByPlanet, input.SiderealAscendantLongitude, moment,
            input.AscendantWithheldReason));
    }

    /// <summary>The port's view of the rules over one chart.</summary>
    public static KundaliBalaComputation Of(ShadbalaChart chart)
    {
        var shadbala = Shadbala.Compute(chart);
        var bhava = BhavaBala.Compute(chart, shadbala);
        return new KundaliBalaComputation(
            shadbala.Planets.Select(planet => new KundaliShadbalaResult(planet.Planet,
                planet.Components.Select(component => new KundaliShadbalaComponent(component.Component,
                    component.Rupas, component.Basis, component.State)
                {
                    Parts = component.Parts.Select(part => new KundaliShadbalaPartResult(part.Name, part.Virupas))
                        .ToArray()
                }).ToArray(),
                planet.TotalRupas, planet.ComponentsWithheld, planet.RequiredRupas, planet.RatioToThreshold,
                planet.ComponentsInTotal, planet.ComponentsExcludedFromTotal)
            {
                IshtaPhala = planet.IshtaPhala,
                KashtaPhala = planet.KashtaPhala,
                Rank = planet.Rank,
            }).ToArray(),
            bhava.Houses.Select(house => new KundaliBhavaBalaResult(house.Number, house.Components,
                house.TotalRupas) { Rank = house.Rank }).ToArray(),
            shadbala.Gaps.Concat(bhava.Gaps).Select(gap => new KundaliBalaGap(gap.Path, gap.Reason)).ToArray(),
            shadbala.IsComplete);
    }
}
