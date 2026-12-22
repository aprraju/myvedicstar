using MyVedicStar.Kundali.Shared;

namespace MyVedicStar.Kundali.Business;

/// <summary>
/// Jaimini points and upagrahas as a port. The rules live in the calculation project; Business decides only whether
/// a section may be built and who may read it.
/// </summary>
public interface IKundaliSpecialPointsRules
{
    /// <summary>Karakas, Karakamsa, the Karakamsa and Swamsa charts and the Arudha padas, from the nine published
    /// grahas and the published ascendant.</summary>
    KundaliJaiminiSection Jaimini(IReadOnlyList<KundaliEngineGrahaPosition> grahas, double ascendant);

    /// <summary>The seven upagrahas and their chart. Gulika and Mandi are withheld, with a reason, when they cannot be
    /// cast for this birth.</summary>
    KundaliUpagrahasSection Upagrahas(KundaliEngineInput birth, IReadOnlyList<KundaliEngineGrahaPosition> grahas,
        double? ascendant);
}

/// <summary>Default when composition wires no rules: refuses rather than answering with empty points.</summary>
internal sealed class UnconfiguredSpecialPointsRules : IKundaliSpecialPointsRules
{
    public KundaliJaiminiSection Jaimini(IReadOnlyList<KundaliEngineGrahaPosition> grahas, double ascendant) =>
        throw new InvalidOperationException("No Jaimini rules are registered.");

    public KundaliUpagrahasSection Upagrahas(KundaliEngineInput birth,
        IReadOnlyList<KundaliEngineGrahaPosition> grahas, double? ascendant) =>
        throw new InvalidOperationException("No upagraha rules are registered.");
}
