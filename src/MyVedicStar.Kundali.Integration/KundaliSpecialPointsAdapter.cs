using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using MyVedicStar.Astronomy.Calculation;
using MyVedicStar.Kundali.Business;
using MyVedicStar.Kundali.Calculation;
using MyVedicStar.Kundali.Shared;

namespace MyVedicStar.Kundali.Integration;

/// <summary>Adapts the pure Jaimini and upagraha sections to the business port. No logic of its own.</summary>
internal sealed class KundaliSpecialPointsAdapter(IAyanamsa ayanamsa, ISunEventCalculator sunEvents)
    : IKundaliSpecialPointsRules
{
    private SpecialPointsSectionBuilder Builder(string? setting = null) =>
        new(KundaliAyanamsas.Resolve(ayanamsa, setting), sunEvents, KundaliAscendantGate.Value);

    public IReadOnlyList<string> KarakaSchemes => SpecialPointsSectionBuilder.KarakaSchemes;

    public KundaliJaiminiSection Jaimini(IReadOnlyList<KundaliEngineGrahaPosition> grahas, double ascendant,
        string karakaScheme) =>
        Builder().Jaimini(Longitudes(grahas), ascendant, karakaScheme);

    public KundaliUpagrahasSection Upagrahas(KundaliEngineInput birth,
        IReadOnlyList<KundaliEngineGrahaPosition> grahas, double? ascendant)
    {
        ArgumentNullException.ThrowIfNull(birth);
        return Builder(birth.Ayanamsa).Upagrahas(new KundaliCalculationRequest(birth.BirthDate, birth.BirthTimeMode, birth.BirthTime,
            birth.Latitude, birth.Longitude, birth.TimezoneId, birth.Ayanamsa), Longitudes(grahas), ascendant);
    }

    private static Dictionary<string, double> Longitudes(IReadOnlyList<KundaliEngineGrahaPosition> grahas)
    {
        ArgumentNullException.ThrowIfNull(grahas);
        return grahas.Where(graha => graha.SiderealLongitude.HasValue)
            .ToDictionary(graha => graha.Graha, graha => graha.SiderealLongitude!.Value, StringComparer.Ordinal);
    }
}

/// <summary>The ascendant gate the natal engine applies, from the same reference set, computed once.</summary>
internal static class KundaliAscendantGate
{
    private static readonly Lazy<AscendantValidation> Gate =
        new(() => AscendantCalculator.Validate(AscendantReferenceSet.Load()));

    public static AscendantValidation Value => Gate.Value;
}

public static class KundaliSpecialPointsRegistration
{
    /// <summary>Registers the real Jaimini and upagraha rules. Needs the astronomy services for sunrise.</summary>
    public static IServiceCollection AddKundaliSpecialPointsRules(this IServiceCollection services)
    {
        services.Replace(ServiceDescriptor.Scoped<IKundaliSpecialPointsRules, KundaliSpecialPointsAdapter>());
        return services;
    }
}
