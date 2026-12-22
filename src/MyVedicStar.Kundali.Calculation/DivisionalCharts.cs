namespace MyVedicStar.Kundali.Calculation;

/// <summary>
/// Divisional (varga) chart mapping: maps a sidereal longitude in a source sign to the sign it occupies in a
/// higher-division chart.
/// </summary>
/// <remarks>
/// <para><b>Scope: the sixteen vargas of BPHS ch. 6 (Shodashavarga).</b> Every chart is an equal partition of the sign
/// (D30 excepted, whose parts are unequal) and the divisional sign is the part index counted on from a starting sign
/// fixed by the source sign's parity, mobility or element. The starting-sign rules are BPHS ch. 6 as translated by
/// R. Santhanam (Ranjan Publications, vol. 1), the varga-construction slokas that precede the Shashtiamsa:</para>
/// <list type="bullet">
/// <item>D4 Chaturthamsa: the sign itself, then the 4th, 7th and 10th from it.</item>
/// <item>D16 Shodasamsa: from Aries for a movable sign, Leo for a fixed sign, Sagittarius for a dual sign.</item>
/// <item>D20 Vimsamsa: from Aries for a movable sign, Sagittarius for a fixed sign, Leo for a dual sign.</item>
/// <item>D24 Chaturvimsamsa: from Leo for an odd sign, Cancer for an even sign.</item>
/// <item>D27 Saptavimsamsa / Bhamsa: from Aries, Cancer, Libra and Capricorn for fiery, earthy, airy and
/// watery signs.</item>
/// <item>D40 Khavedamsa: from Aries for an odd sign, Libra for an even sign.</item>
/// <item>D45 Akshavedamsa: from Aries for a movable sign, Leo for a fixed sign, Sagittarius for a dual
/// sign.</item>
/// </list>
/// <para><b>D60 (Shashtiamsa)</b> follows BPHS ch. 6, slokas 33-41 (R. Santhanam translation, vol. 1): "ignore the sign
/// position of a planet and take the degrees etc. it traversed in that sign. Multiply that figure by 2 and divide the
/// degrees by 12. Add 1 to the remainder which will indicate the sign" - counted from the sign the graha occupies. The
/// part index is the whole number of half-degrees elapsed (0-59), and the D60 sign is that index modulo 12 counted on
/// from the source sign. Santhanam's worked note: Venus at Capricorn 13 deg 25 min gives 26 parts, remainder 2, the
/// 3rd sign from Capricorn: Pisces. The capability boundary still lists D60 as provisional: the rule is exact, but a
/// half-degree cut is narrower than the position accuracy budget, so the chart is published as provisional.</para>
/// <para>No claim is made that any mapping here matches a published ephemeris: these are the classical construction
/// rules, tested as rules. Validating them against a computed chart is a separate task requiring a reference.</para>
/// </remarks>
public static class DivisionalCharts
{
    /// <summary>Degrees per sign.</summary>
    private const double DegreesPerSign = 30.0;

    /// <summary>The sixteen vargas of BPHS ch. 6, every one of which this class implements.</summary>
    public static readonly IReadOnlyList<int> ImplementedDivisions = [1, 2, 3, 4, 7, 9, 10, 12, 16, 20, 24, 27, 30, 40, 45, 60];

    /// <summary>True when the mapping rule for this division is implemented here.</summary>
    public static bool IsImplemented(int divisions) => ImplementedDivisions.Contains(divisions);

    /// <summary>
    /// The sign index (0 = Aries) of <paramref name="siderealLongitude"/> in the given divisional chart.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">The division is not implemented, so no value is invented.</exception>
    public static int SignIn(int divisions, double siderealLongitude)
    {
        // Rejecting rather than approximating: a wrong divisional sign is indistinguishable from a right one once it
        // leaves this method, so the only safe behaviour is to refuse.
        if (!IsImplemented(divisions))
        {
            throw new ArgumentOutOfRangeException(nameof(divisions), divisions,
                "This divisional chart's mapping rule is not implemented.");
        }

        var normalized = Normalize(siderealLongitude);
        var sourceSign = (int)Math.Floor(normalized / DegreesPerSign) % 12;
        var withinSign = normalized - (sourceSign * DegreesPerSign);

        // Which equal part of the sign the longitude falls in. Clamped so a longitude of exactly the sign boundary
        // cannot produce an index one past the end through floating-point error.
        var part = Math.Min((int)Math.Floor(withinSign / (DegreesPerSign / divisions)), divisions - 1);

        return divisions switch
        {
            // D1 is the birth chart itself.
            1 => sourceSign,

            // D2 (Hora): the classical rule splits into only two signs - Leo for the first half of an odd sign and the
            // second half of an even sign, Cancer otherwise. Not a cyclic shift, handled explicitly.
            2 => HoraSign(sourceSign, part),

            // D3 (Drekkana): three parts, counted from the sign itself, the 5th and the 9th.
            3 => (sourceSign + (part * 4)) % 12,

            // D4 (Chaturthamsa): the sign itself, then the 4th, 7th and 10th from it (BPHS ch. 6).
            4 => (sourceSign + (part * 3)) % 12,

            // D7 (Saptamsa): counted from the sign itself for odd signs, from the 7th for even.
            7 => (sourceSign + (IsOddSign(sourceSign) ? part : part + 6)) % 12,

            // D9 (Navamsa): counted from the sign itself for movable signs, the 9th for fixed, the 5th for dual.
            9 => (sourceSign + NavamsaStart(sourceSign) + part) % 12,

            // D10 (Dasamsa): from the sign itself for odd, from the 9th for even.
            10 => (sourceSign + (IsOddSign(sourceSign) ? part : part + 8)) % 12,

            // D12 (Dwadasamsa): twelve parts counted from the sign itself.
            12 => (sourceSign + part) % 12,

            // D16 (Shodasamsa): from Aries / Leo / Sagittarius for movable / fixed / dual signs (BPHS ch. 6).
            16 => (ByMobility(sourceSign, 0, 4, 8) + part) % 12,

            // D20 (Vimsamsa): from Aries / Sagittarius / Leo for movable / fixed / dual signs (BPHS ch. 6).
            20 => (ByMobility(sourceSign, 0, 8, 4) + part) % 12,

            // D24 (Chaturvimsamsa): from Leo for odd signs, Cancer for even signs (BPHS ch. 6).
            24 => ((IsOddSign(sourceSign) ? 4 : 3) + part) % 12,

            // D27 (Saptavimsamsa): from Aries / Cancer / Libra / Capricorn for fiery / earthy / airy / watery signs
            // (BPHS ch. 6). The element cycles every four signs from Aries, so the start is 3 x (sign mod 4).
            27 => ((3 * (sourceSign % 4)) + part) % 12,

            // D40 (Khavedamsa): from Aries for odd signs, Libra for even signs (BPHS ch. 6).
            40 => ((IsOddSign(sourceSign) ? 0 : 6) + part) % 12,

            // D45 (Akshavedamsa): from Aries / Leo / Sagittarius for movable / fixed / dual signs (BPHS ch. 6).
            45 => (ByMobility(sourceSign, 0, 4, 8) + part) % 12,

            // D30 (Trimsamsa): unequal parts by sign parity - five divisions in odd signs, five different ones in even.
            30 => TrimsamsaSign(sourceSign, withinSign),

            // D60 (Shashtiamsa): sixty half-degree parts counted on from the sign itself, BPHS 6.33.
            60 => (sourceSign + (part % 12)) % 12,

            _ => throw new ArgumentOutOfRangeException(nameof(divisions), divisions,
                "This divisional chart's mapping rule is not implemented.")
        };
    }

    /// <summary>Sign name for a zero-based index.</summary>
    public static string NameOf(int signIndex) => Names[NormalizeIndex(signIndex)];

    private static readonly string[] Names =
    [
        "Aries", "Taurus", "Gemini", "Cancer", "Leo", "Virgo",
        "Libra", "Scorpio", "Sagittarius", "Capricorn", "Aquarius", "Pisces"
    ];

    private static bool IsOddSign(int signIndex) => signIndex % 2 == 0;

    /// <summary>Movable (0), fixed (1) or dual (2) - the triplicity that drives the Navamsa start.</summary>
    private static int NavamsaStart(int signIndex) => (signIndex % 3) switch
    {
        0 => 0,   // movable: from the sign itself
        1 => 8,   // fixed: from the 9th
        _ => 4    // dual: from the 5th
    };

    /// <summary>The starting sign for a movable, fixed or dual source sign.</summary>
    private static int ByMobility(int signIndex, int movable, int @fixed, int dual) => (signIndex % 3) switch
    {
        0 => movable,
        1 => @fixed,
        _ => dual
    };

    private static int HoraSign(int sourceSign, int part) =>
        IsOddSign(sourceSign)
            ? (part == 0 ? 4 : 3)   // odd: Leo then Cancer
            : (part == 0 ? 3 : 4);  // even: Cancer then Leo

    /// <summary>
    /// Trimsamsa uses unequal parts: 5,5,8,7,5 degrees in odd signs and the reverse attribution in even signs.
    /// </summary>
    private static int TrimsamsaSign(int sourceSign, double withinSign)
    {
        // Part boundaries differ by parity, so the mapping is tabulated rather than computed from a formula that
        // would hide the asymmetry.
        (double Limit, int Sign)[] table = IsOddSign(sourceSign)
            ? [(5.0, 0), (10.0, 10), (18.0, 8), (25.0, 2), (30.0, 6)]    // Mars, Saturn, Jupiter, Mercury, Venus
            : [(5.0, 1), (12.0, 5), (20.0, 11), (25.0, 9), (30.0, 7)];   // Venus, Mercury, Jupiter, Saturn, Mars

        foreach (var (limit, sign) in table)
        {
            if (withinSign < limit)
                return sign;
        }

        return table[^1].Sign;
    }

    private static int NormalizeIndex(int signIndex)
    {
        var wrapped = signIndex % 12;
        return wrapped < 0 ? wrapped + 12 : wrapped;
    }

    private static double Normalize(double degrees)
    {
        var wrapped = degrees % 360.0;
        return wrapped < 0 ? wrapped + 360.0 : wrapped;
    }
}
