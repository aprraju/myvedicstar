namespace MyVedicStar.Kundali.Calculation;

/// <summary>
/// Planetary states (avasthas) of the seven grahas: Baladi, Jagradadi and Deeptadi, per BPHS ch. 45 (Santhanam).
/// </summary>
/// <remarks>
/// <list type="bullet">
/// <item><b>Baladi (45.3-4)</b>: six degrees each - Bala (infant), Kumara (youthful), Yuva (adolescent), Vriddha (old),
/// Mrita (dead) - in ascending order in odd signs and reversed in even signs. Result grades 1/4, 1/2, full, negligible,
/// nil.</item>
/// <item><b>Jagradadi (45.5-6)</b>: Jagrat (awake) in own sign or exaltation; Swapna (dreaming) in a friend's or
/// neutral's sign; Sushupti (sleeping) in an enemy's sign or debilitation. Friend/neutral/enemy is the natural
/// relationship to the sign lord (BPHS 3.55).</item>
/// <item><b>Deeptadi (45.7-10)</b>: Deepta in exaltation, Swastha in own sign, Pramudita in a great friend's sign,
/// Santa in a friend's sign, Deena in a neutral's sign, Khala in an enemy's sign; besides these, Vikala "in the company
/// of a malefic" and Kopa when "eclipsed by the Sun". Santhanam's list names these eight. Great friend/friend/neutral/
/// enemy is the compound relationship to the sign lord (BPHS 3.57-58), the only one that has a "great friend"; a great
/// enemy's sign is read as Khala. Vikala and Kopa are overlays reported alongside the sign state: Vikala when a natural
/// malefic (Sun, Mars, Saturn, Rahu, Ketu) occupies the same sign, Kopa when combust by the orbs the dignity rules
/// use.</item>
/// </list>
/// </remarks>
public static class GrahaAvasthas
{
    /// <summary>Identifies these rules.</summary>
    public const string RulesVersion = "avasthas-bphs-45-1";

    private static readonly string[] BaladiOdd = ["bala", "kumara", "yuva", "vriddha", "mrita"];

    private static readonly string[] NaturalMalefics = ["Sun", "Mars", "Saturn", "Rahu", "Ketu"];

    /// <summary>One graha's states.</summary>
    /// <param name="Deeptadi">The sign-based Deeptadi state.</param>
    /// <param name="DeeptadiOverlays">Vikala and/or Kopa when they apply; empty otherwise.</param>
    public sealed record Result(string Graha, string Baladi, string Jagradadi, string Deeptadi,
        IReadOnlyList<string> DeeptadiOverlays);

    /// <summary>The Baladi state of a longitude (BPHS 45.3).</summary>
    public static string Baladi(double siderealLongitude)
    {
        var longitude = KundaliEngine.Normalize(siderealLongitude);
        var sign = KundaliEngine.SignOf(longitude);
        var part = Math.Min((int)Math.Floor((longitude - (sign * 30.0)) / 6.0), 4);
        var odd = sign % 2 == 0;
        return BaladiOdd[odd ? part : 4 - part];
    }

    /// <summary>
    /// States for each of the seven grahas present in <paramref name="longitudes"/>. Rahu and Ketu, when present, are
    /// used only as malefic company for Vikala.
    /// </summary>
    /// <param name="retrograde">Retrograde flags for the combustion orbs of Mercury and Venus; absent means direct.</param>
    public static IReadOnlyList<Result> Compute(IReadOnlyDictionary<string, double> longitudes,
        IReadOnlyDictionary<string, bool> retrograde)
    {
        ArgumentNullException.ThrowIfNull(longitudes);
        ArgumentNullException.ThrowIfNull(retrograde);

        var signs = longitudes.ToDictionary(pair => pair.Key, pair => KundaliEngine.SignOf(pair.Value),
            StringComparer.Ordinal);
        var results = new List<Result>();
        foreach (var graha in GrahaFriendship.Grahas)
        {
            if (!longitudes.TryGetValue(graha, out var longitude))
                continue;

            var sign = signs[graha];
            var dignity = PlanetaryDignity.Of(graha, longitude);
            var exalted = dignity == "Exalted";
            var debilitated = dignity == "Debilitated";
            var own = PlanetaryDignity.OwnsSign(graha, sign);
            var lord = PlanetaryDignity.SignRuler(sign);

            var natural = PlanetaryDignity.NaturalRelationship(graha, lord);
            var jagradadi = own || exalted ? "jagrat" : debilitated || natural < 0 ? "sushupti" : "swapna";

            string deeptadi;
            if (exalted)
                deeptadi = "deepta";
            else if (own)
                deeptadi = "swastha";
            else
            {
                var compound = signs.TryGetValue(lord, out var lordSign)
                    ? natural + GrahaFriendship.Temporal(sign, lordSign)
                    : (int?)null;
                deeptadi = compound switch
                {
                    2 => "pramudita",
                    1 => "santa",
                    0 => "deena",
                    < 0 => "khala",
                    _ => "unknown",
                };
            }

            var overlays = new List<string>(2);
            if (NaturalMalefics.Any(other => other != graha && signs.TryGetValue(other, out var otherSign)
                                                            && otherSign == sign))
                overlays.Add("vikala");
            if (longitudes.TryGetValue("Sun", out var sun) && PlanetaryDignity.IsCombust(graha, longitude, sun,
                    retrograde.TryGetValue(graha, out var isRetro) && isRetro))
                overlays.Add("kopa");

            results.Add(new Result(graha, Baladi(longitude), jagradadi, deeptadi, overlays));
        }

        return results;
    }
}
