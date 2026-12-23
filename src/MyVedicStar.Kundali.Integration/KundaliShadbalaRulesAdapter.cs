using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using MyVedicStar.Astronomy.Calculation;
using MyVedicStar.Kundali.Business;
using MyVedicStar.Kundali.Calculation;

namespace MyVedicStar.Kundali.Integration;

/// <summary>Adapts the pure Shadbala and Bhava Bala rules to the business port. No logic of its own - every decision
/// belongs in the calculation project, where it is testable without a host. The astronomy ports it is given are the
/// host's own, so the birth moment is framed by the same provider that placed the planets.</summary>
internal sealed class KundaliShadbalaRulesAdapter(IEphemeris ephemeris, ISunEventCalculator sunEvents,
    IAyanamsa ayanamsa) : IKundaliShadbalaRules
{
    public string RulesVersion => Shadbala.RulesVersion;

    public string Unit => "rupas";

    public IReadOnlyList<string> ScoredPlanets => Shadbala.ScoredPlanets;

    public IReadOnlyDictionary<string, string> WithheldComponents => Shadbala.WithheldComponents;

    public KundaliBalaComputation Compute(KundaliBalaInput input)
    {
        ArgumentNullException.ThrowIfNull(input);

        var birth = input.Birth;
        var moment = ShadbalaMomentCalculator.For(
            new KundaliCalculationRequest(birth.BirthDate, birth.BirthTimeMode, birth.BirthTime, birth.Latitude,
                birth.Longitude, birth.TimezoneId, birth.Ayanamsa),
            ephemeris, sunEvents, KundaliAyanamsas.Resolve(ayanamsa, birth.Ayanamsa));
        var chart = new ShadbalaChart(input.LongitudeByPlanet, input.SiderealAscendantLongitude, moment,
            input.AscendantWithheldReason);

        var shadbala = Shadbala.Compute(chart);
        var bhava = BhavaBala.Compute(chart, shadbala);

        return new KundaliBalaComputation(
            shadbala.Planets.Select(ToPort).ToArray(),
            bhava.Houses
                .Select(house => new KundaliBhavaBalaResult(house.Number, house.Components, house.TotalRupas)
                {
                    Rank = house.Rank
                })
                .ToArray(),
            shadbala.Gaps.Concat(bhava.Gaps).Select(gap => new KundaliBalaGap(gap.Path, gap.Reason)).ToArray(),
            shadbala.IsComplete);
    }

    private static KundaliShadbalaResult ToPort(Shadbala.PlanetStrength planet) => new(
        planet.Planet,
        planet.Components
            .Select(component => new KundaliShadbalaComponent(
                component.Component, component.Rupas, component.Basis, component.State)
            {
                Parts = component.Parts.Select(part => new KundaliShadbalaPartResult(part.Name, part.Virupas)).ToArray()
            })
            .ToArray(),
        planet.TotalRupas,
        planet.ComponentsWithheld,
        planet.RequiredRupas,
        planet.RatioToThreshold,
        planet.ComponentsInTotal,
        planet.ComponentsExcludedFromTotal)
    {
        IshtaPhala = planet.IshtaPhala,
        KashtaPhala = planet.KashtaPhala,
        Rank = planet.Rank,
    };
}

public static class KundaliShadbalaRulesRegistration
{
    /// <summary>Registers the real rules. Needs the astronomy services (AddAstronomy) for the birth moment's frame.</summary>
    public static IServiceCollection AddKundaliShadbalaRules(this IServiceCollection services)
    {
        services.Replace(ServiceDescriptor.Scoped<IKundaliShadbalaRules, KundaliShadbalaRulesAdapter>());
        return services;
    }
}
