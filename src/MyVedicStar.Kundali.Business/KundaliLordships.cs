namespace MyVedicStar.Kundali.Business;

/// <summary>
/// The two classical lordship tables a planet table reads from: the ruler of each sign and the lord of each nakshatra.
/// </summary>
/// <remarks>
/// <para>These are fixed tables, not calculations. Sign rulership is Brihat Parashara Hora Shastra ch. 3 (Mars rules
/// Aries and Scorpio, Venus Taurus and Libra, Mercury Gemini and Virgo, Moon Cancer, Sun Leo, Jupiter Sagittarius and
/// Pisces, Saturn Capricorn and Aquarius); the nodes rule no sign in this scheme. Nakshatra lords follow the Vimshottari
/// sequence (BPHS ch. 46), Ketu ruling Ashwini, Magha and Mula and the nine lords repeating three times.</para>
/// <para>Kept in Business rather than read from the calculation project, which Business does not reference; the
/// calculation project's own rulership (PlanetaryDignity.SignRuler) is the same table.</para>
/// </remarks>
public static class KundaliLordships
{
    private static readonly string[] SignRulers =
        ["Mars", "Venus", "Mercury", "Moon", "Sun", "Mercury", "Venus", "Mars", "Jupiter", "Saturn", "Saturn", "Jupiter"];

    private static readonly string[] VimshottariSequence =
        ["Ketu", "Venus", "Sun", "Moon", "Mars", "Rahu", "Jupiter", "Saturn", "Mercury"];

    /// <summary>Ruler of a sign, 0 = Aries.</summary>
    public static string SignRuler(int signIndex) => SignRulers[((signIndex % 12) + 12) % 12];

    /// <summary>Lord of a nakshatra, 0 = Ashwini.</summary>
    public static string NakshatraLord(int nakshatraIndex) => VimshottariSequence[((nakshatraIndex % 27) + 27) % 27 % 9];

    /// <summary>
    /// The whole-sign houses a planet lords, counted from the ascendant's sign, ascending. Empty for the nodes, which
    /// rule no sign here.
    /// </summary>
    public static IReadOnlyList<int> HousesLordedBy(string planet, int ascendantSign) =>
        Enumerable.Range(0, 12)
            .Where(sign => SignRulers[sign] == planet)
            .Select(sign => ((sign - ascendantSign + 12) % 12) + 1)
            .Order()
            .ToArray();
}
