using MyVedicStar.Kundali.Shared;

namespace MyVedicStar.Kundali.Business;

/// <summary>
/// The KP (Krishnamurti Paddhati) rules as a port. The cusps, sub-lord table and significators live in the calculation
/// project; Business decides only whether the chart may be cast and who may read it.
/// </summary>
public interface IKundaliKpRules
{
    /// <summary>Casts the KP chart for an exact birth whose ascendant and nine grahas are all published.</summary>
    /// <param name="birth">The birth input the grahas were computed from.</param>
    /// <param name="lahiriGrahas">The nine published grahas, sidereal under the engine's Lahiri ayanamsa.</param>
    KundaliKpSection Cast(KundaliEngineInput birth, IReadOnlyList<KundaliEngineGrahaPosition> lahiriGrahas);

    /// <summary>The ruling planets at an instant and place. The ascendant part is withheld (with a reason) where the
    /// ascendant is not published for that latitude.</summary>
    KundaliKpRulingPlanets RulingPlanets(DateTimeOffset at, decimal latitude, decimal longitude, string timezoneId);
}

/// <summary>Default when composition wires no KP rules: refuses rather than answering with an empty chart.</summary>
internal sealed class UnconfiguredKpRules : IKundaliKpRules
{
    public KundaliKpSection Cast(KundaliEngineInput birth, IReadOnlyList<KundaliEngineGrahaPosition> lahiriGrahas) =>
        throw new InvalidOperationException("No KP rules are registered.");

    public KundaliKpRulingPlanets RulingPlanets(DateTimeOffset at, decimal latitude, decimal longitude,
        string timezoneId) =>
        throw new InvalidOperationException("No KP rules are registered.");
}
