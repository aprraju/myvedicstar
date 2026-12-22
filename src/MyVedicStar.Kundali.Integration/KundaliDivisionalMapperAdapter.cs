using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using MyVedicStar.Kundali.Business;
using MyVedicStar.Kundali.Calculation;

namespace MyVedicStar.Kundali.Integration;

/// <summary>
/// Adapts the pure divisional mapper to the business port. No logic of its own: the rule stays in one place and
/// Business sees only the abstraction.
/// </summary>
internal sealed class KundaliDivisionalMapperAdapter : IKundaliDivisionalMapper
{
    public bool IsImplemented(int divisional) => DivisionalCharts.IsImplemented(divisional);

    public int SignIn(int divisional, double siderealLongitude) =>
        DivisionalCharts.SignIn(divisional, siderealLongitude);
}

public static class KundaliDivisionalMapperRegistration
{
    /// <summary>Replaces the business fallback with the real mapper.</summary>
    public static IServiceCollection AddKundaliDivisionalMapper(this IServiceCollection services)
    {
        services.Replace(ServiceDescriptor.Scoped<IKundaliDivisionalMapper, KundaliDivisionalMapperAdapter>());
        return services;
    }
}


/// <summary>Adapts the pure Bhava Chalit rules to the business port. No logic of its own.</summary>
internal sealed class KundaliBhavaRulesAdapter : IKundaliBhavaRules
{
    public string RulesVersion => BhavaChalit.RulesVersion;

    public string DrishtiRulesVersion => BhavaChalit.DrishtiRulesVersion;

    public IReadOnlyList<string> AspectingPlanets => BhavaChalit.AspectingPlanets;

    public IReadOnlyList<KundaliBhavaArc> Bhavas(double ascendant,
        IReadOnlyDictionary<string, double> longitudeByGraha) =>
        BhavaChalit.Bhavas(ascendant, longitudeByGraha)
            .Select(bhava => new KundaliBhavaArc(bhava.Number, bhava.Start, bhava.Mid, bhava.End, bhava.Planets))
            .ToArray();

    public IReadOnlyList<KundaliBhavaAspect> AspectsOnMadhyas(double ascendant,
        IReadOnlyDictionary<string, double> longitudeByPlanet) =>
        BhavaChalit.AspectsOnMadhyas(ascendant, longitudeByPlanet)
            .Select(aspect => new KundaliBhavaAspect(aspect.Planet, aspect.IsBenefic, aspect.Virupas))
            .ToArray();
}

public static class KundaliBhavaRulesRegistration
{
    /// <summary>Replaces the business fallback with the real bhava rules.</summary>
    public static IServiceCollection AddKundaliBhavaRules(this IServiceCollection services)
    {
        services.Replace(ServiceDescriptor.Scoped<IKundaliBhavaRules, KundaliBhavaRulesAdapter>());
        return services;
    }
}
