using MyVedicStar.Kundali.Shared;

namespace MyVedicStar.Kundali.Business;

/// <summary>
/// Maps the Bala rules' computation to the published KUN-12 section. Kept out of the facade so the facade only
/// orchestrates (read profile, run engine, call rules) and this mapping is testable on its own.
/// </summary>
internal static class KundaliBalaSectionMapper
{
    public static KundaliBalaSection ToSection(string rulesVersion, string unit, KundaliBalaComputation computed,
        List<KundaliUnsupportedField> unsupported)
    {
        var planets = computed.Planets
            .Select(planet => new KundaliShadbalaPlanet(
                planet.Planet,
                planet.Components.ToDictionary(component => component.Component, component => component.Rupas,
                    StringComparer.Ordinal),
                planet.Components.ToDictionary(component => component.Component, component => component.State,
                    StringComparer.Ordinal),
                planet.TotalRupas,
                planet.RequiredRupas,
                planet.RatioToThreshold,
                planet.ComponentsWithheld,
                planet.ComponentsInTotal,
                planet.ComponentsExcludedFromTotal)
            {
                ComponentParts = planet.Components.ToDictionary(component => component.Component,
                    component => (IReadOnlyList<KundaliShadbalaSubPart>)component.Parts
                        .Select(part => new KundaliShadbalaSubPart(part.Name, part.Virupas)).ToArray(),
                    StringComparer.Ordinal),
                IshtaPhala = planet.IshtaPhala,
                KashtaPhala = planet.KashtaPhala,
                Rank = planet.Rank,
            })
            .ToArray();

        var houses = computed.Houses
            .Select(house => new KundaliBhavaBalaHouse(house.House, house.Components, house.TotalRupas)
            {
                Rank = house.Rank
            })
            .ToArray();

        // Every withheld component, sub-part or house is named once at section level, so a consumer reading only the
        // top level still learns why Complete is false without walking every planet.
        foreach (var gap in computed.Gaps)
            unsupported.Add(new KundaliUnsupportedField(gap.Path, gap.Reason));

        return new KundaliBalaSection(rulesVersion, unit, computed.Complete, planets, houses, unsupported);
    }
}
