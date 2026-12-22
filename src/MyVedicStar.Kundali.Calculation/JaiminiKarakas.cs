namespace MyVedicStar.Kundali.Calculation;

/// <summary>
/// Jaimini Chara (variable) karakas and the Sthira (fixed) karakas.
/// </summary>
/// <remarks>
/// <para><b>Chara karakas - BPHS ch. 32 slokas 3-17 (Santhanam).</b> The graha that has traversed the most degrees of
/// its sign is the Atmakaraka; the rest follow in descending order of degrees within the sign. Ties are broken by
/// minutes, then seconds (sloka 3-8). Two schemes are offered, both from the same chapter:</para>
/// <list type="bullet">
/// <item><see cref="SevenKarakaScheme"/> (default): the seven grahas Sun to Saturn, with Matru and Putra karaka treated
/// as one (sloka 13-17, "some consider Matrukaraka and Putrakaraka as identical"): Atma, Amatya, Bhratru, Matru (also
/// Putra), Pitru, Gnati, Dara.</item>
/// <item><see cref="EightKarakaScheme"/>: Rahu added, his degrees counted from the end of his sign (30 minus his
/// degrees, sloka 3-8): Atma, Amatya, Bhratru, Matru, Pitru, Putra, Gnati, Dara - the scheme of Santhanam's worked
/// table for the standard nativity.</item>
/// </list>
/// <para>Two grahas identical to the arc-second share one karaka (sloka 13-17); the result flags such a tie rather than
/// silently ordering them.</para>
/// <para><b>Sthira karakas - BPHS 32.22-24</b>: Sun father, Moon mother, Mars siblings, Mercury maternal relatives,
/// Jupiter children, Venus spouse, Saturn longevity. Slokas 18-21 add that the stronger of the Sun and Venus signifies
/// the father and the stronger of the Moon and Mars the mother; that alternative is carried as a note.</para>
/// </remarks>
public static class JaiminiKarakas
{
    /// <summary>Identifies these rules.</summary>
    public const string RulesVersion = "karakas-bphs-32-1";

    /// <summary>Seven grahas, Matru = Putra (BPHS 32.13-17).</summary>
    public const string SevenKarakaScheme = "bphs-7";

    /// <summary>Eight grahas including Rahu (BPHS 32.3-8 and the Santhanam table).</summary>
    public const string EightKarakaScheme = "bphs-8";

    /// <summary>The supported schemes; the first is the default.</summary>
    public static readonly IReadOnlyList<string> Schemes = [SevenKarakaScheme, EightKarakaScheme];

    private static readonly string[] SevenGrahas = ["Sun", "Moon", "Mars", "Mercury", "Jupiter", "Venus", "Saturn"];

    private static readonly string[] SevenRoles = ["atma", "amatya", "bhratru", "matru", "pitru", "gnati", "dara"];

    private static readonly string[] EightRoles = ["atma", "amatya", "bhratru", "matru", "pitru", "putra", "gnati", "dara"];

    /// <summary>One chara karaka.</summary>
    /// <param name="DegreesInSign">The degrees the ranking used (for Rahu, 30 minus his degrees in the sign).</param>
    /// <param name="TiedWithPrevious">True when identical to the arc-second with the karaka above it.</param>
    public sealed record CharaKaraka(string Role, string Graha, double DegreesInSign, bool TiedWithPrevious);

    /// <summary>One fixed karaka.</summary>
    public sealed record SthiraKaraka(string Graha, string Signifies, string? Note);

    /// <summary>True for a scheme code this type implements.</summary>
    public static bool IsKnownScheme(string scheme) => Schemes.Contains(scheme, StringComparer.Ordinal);

    /// <summary>
    /// The chara karakas under <paramref name="scheme"/>, or null when any required graha's longitude is missing.
    /// </summary>
    public static IReadOnlyList<CharaKaraka>? Chara(IReadOnlyDictionary<string, double> siderealLongitudes, string scheme)
    {
        ArgumentNullException.ThrowIfNull(siderealLongitudes);
        if (!IsKnownScheme(scheme))
            throw new ArgumentOutOfRangeException(nameof(scheme), scheme, "Unknown chara karaka scheme.");

        var eight = scheme == EightKarakaScheme;
        var grahas = eight ? [.. SevenGrahas, "Rahu"] : SevenGrahas;
        if (!grahas.All(siderealLongitudes.ContainsKey))
            return null;

        var ranked = grahas
            .Select(graha => (Graha: graha, Degrees: DegreesForRanking(graha, siderealLongitudes[graha])))
            .OrderByDescending(entry => ArcSeconds(entry.Degrees))
            .ThenBy(entry => Array.IndexOf(grahas, entry.Graha))
            .ToArray();

        var roles = eight ? EightRoles : SevenRoles;
        return ranked.Select((entry, index) => new CharaKaraka(roles[index], entry.Graha, entry.Degrees,
                index > 0 && ArcSeconds(ranked[index - 1].Degrees) == ArcSeconds(entry.Degrees)))
            .ToArray();
    }

    /// <summary>The fixed karakas of BPHS 32.22-24, with the 32.18-21 alternatives as notes.</summary>
    public static readonly IReadOnlyList<SthiraKaraka> Sthira =
    [
        new("Sun", "father", "BPHS 32.18-21: the stronger of the Sun and Venus signifies the father."),
        new("Moon", "mother", "BPHS 32.18-21: the stronger of the Moon and Mars signifies the mother."),
        new("Mars", "siblings", null),
        new("Mercury", "maternal-relatives", null),
        new("Jupiter", "children", null),
        new("Venus", "spouse", null),
        new("Saturn", "longevity", null),
    ];

    private static double DegreesForRanking(string graha, double siderealLongitude)
    {
        var longitude = KundaliEngine.Normalize(siderealLongitude);
        var inSign = longitude - (KundaliEngine.SignOf(longitude) * 30.0);
        return graha == "Rahu" ? 30.0 - inSign : inSign;
    }

    private static long ArcSeconds(double degrees) => (long)Math.Floor((degrees * 3600.0) + 1e-6);
}
