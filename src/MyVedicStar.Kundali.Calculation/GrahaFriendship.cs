namespace MyVedicStar.Kundali.Calculation;

/// <summary>
/// Planetary relationships among the seven grahas, as three matrices: natural (naisargika), temporal (tatkalika) and
/// five-fold compound (panchadha).
/// </summary>
/// <remarks>
/// <para><b>Source.</b> BPHS ch. 3 (Santhanam): sloka 55 for the natural relationships (read from the same table the
/// dignity and Shadbala rules use, <see cref="PlanetaryDignity.NaturalRelationship"/>, so no two sections can disagree
/// about who is a friend); sloka 56 for the temporal one - a graha in the 2nd, 3rd, 4th, 10th, 11th or 12th sign from
/// another is its temporary friend, otherwise its temporary enemy; slokas 57-58 for the compound: the sum of the two,
/// giving great friend (+2), friend (+1), neutral (0), enemy (-1), great enemy (-2).</para>
/// <para>Each matrix is directed: row = the graha, column = the graha it regards. The diagonal is absent.</para>
/// </remarks>
public static class GrahaFriendship
{
    /// <summary>Identifies these rules.</summary>
    public const string RulesVersion = "friendship-bphs-3";

    /// <summary>The seven grahas the relationships are defined for, Sun to Saturn.</summary>
    public static readonly IReadOnlyList<string> Grahas = ["Sun", "Moon", "Mars", "Mercury", "Jupiter", "Venus", "Saturn"];

    /// <summary>Compound relationship labels, indexed by value + 2.</summary>
    public static readonly IReadOnlyList<string> CompoundLabels =
        ["great-enemy", "enemy", "neutral", "friend", "great-friend"];

    /// <summary>One directed relationship.</summary>
    /// <param name="Natural">-1 enemy, 0 neutral, +1 friend.</param>
    /// <param name="Temporal">-1 or +1, null when the signs are not known.</param>
    /// <param name="Compound">-2..+2, null when the temporal relationship is not known.</param>
    public sealed record Relation(string From, string To, int Natural, int? Temporal, int? Compound);

    /// <summary>Label for a natural relationship value.</summary>
    public static string NaturalLabel(int value) => value switch { > 0 => "friend", < 0 => "enemy", _ => "neutral" };

    /// <summary>Label for a temporal relationship value.</summary>
    public static string TemporalLabel(int value) => value > 0 ? "friend" : "enemy";

    /// <summary>Label for a compound relationship value.</summary>
    public static string CompoundLabel(int value) => CompoundLabels[Math.Clamp(value, -2, 2) + 2];

    /// <summary>Temporal relationship of <paramref name="from"/> towards a graha in <paramref name="toSign"/>.</summary>
    public static int Temporal(int fromSign, int toSign)
    {
        var offset = ((toSign - fromSign + 12) % 12) + 1;
        return offset is 2 or 3 or 4 or 10 or 11 or 12 ? 1 : -1;
    }

    /// <summary>
    /// All 42 directed relationships. With <paramref name="signByGraha"/> null (or missing a graha) only the natural
    /// relationship is filled for the affected pairs.
    /// </summary>
    public static IReadOnlyList<Relation> Compute(IReadOnlyDictionary<string, int>? signByGraha)
    {
        var relations = new List<Relation>(42);
        foreach (var from in Grahas)
        {
            foreach (var to in Grahas)
            {
                if (from == to)
                    continue;

                var natural = PlanetaryDignity.NaturalRelationship(from, to);
                int? temporal = signByGraha is not null && signByGraha.TryGetValue(from, out var fromSign)
                                && signByGraha.TryGetValue(to, out var toSign)
                    ? Temporal(fromSign, toSign)
                    : null;
                relations.Add(new Relation(from, to, natural, temporal, natural + temporal));
            }
        }

        return relations;
    }
}
