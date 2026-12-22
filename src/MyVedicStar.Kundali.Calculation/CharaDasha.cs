using NodaTime;

namespace MyVedicStar.Kundali.Calculation;

/// <summary>
/// Chara dasha (Jaimini): sign-based periods driven by the Lagna, in K. N. Rao's widely used variant.
/// </summary>
/// <remarks>
/// <para><b>Variant and sources.</b> K. N. Rao, <i>Predicting through Jaimini's Chara Dasha</i> (Vani Publications), as
/// taught from that book (T. K. Bhowmik, "Chara Dasha Lesson 1", which reprints Rao's sub-period table) and as used in
/// Rao's own published timelines (Journal of Astrology, "Jaimini Chara Dasha - Indira Gandhi"). The unit tests reproduce
/// both the lesson's worked table (22 Mar 2013, New Delhi) and Rao's Indira Gandhi dates.</para>
/// <list type="number">
/// <item><b>Start.</b> The first period is the Lagna sign's, in full, from birth: there is no balance of period.</item>
/// <item><b>Direction.</b> Direct (zodiacal) when the 9th sign from the Lagna is odd-footed (savya: Aries, Taurus, Gemini,
/// Libra, Scorpio, Sagittarius), reverse when it is even-footed (apasavya: Cancer, Leo, Virgo, Capricorn, Aquarius,
/// Pisces).</item>
/// <item><b>Length.</b> Count from the dasha sign to the sign holding its lord - forward when the dasha sign itself is
/// savya, backward when it is apasavya - inclusive, and subtract one. A lord in its own sign gives 12.</item>
/// <item><b>No exaltation/debilitation adjustment.</b> Parashara adds a year for an exalted lord and removes one for a
/// debilitated lord; Rao ignores that exception (P. V. R. Narasimha Rao, Sri Jagannatha Jyotish list, 28 Feb 2005; Jagannatha
/// Hora's "KN Rao's Chara dasa" option likewise), and the lesson's table keeps Capricorn at 3 years with Saturn exalted in
/// Libra and Libra at 5 with Venus exalted in Pisces.</item>
/// <item><b>Scorpio (Mars, Ketu) and Aquarius (Saturn, Rahu).</b> Both lords in the sign: 12. One in the sign: count to the
/// other. Both outside: the stronger - (a) the one conjoined with more grahas; (b) then the exalted one; (c) then the one
/// further advanced in its sign; (d) then the classical lord (Mars, Saturn). Exaltation follows
/// <see cref="PlanetaryDignity"/> (Rahu Gemini, Ketu Sagittarius).</item>
/// <item><b>Second cycle.</b> After the twelve signs the sequence repeats with each period 12 minus its first-cycle length,
/// so two cycles total 144 years. A zero-length period occupies no time and is not listed.</item>
/// <item><b>Antardashas.</b> Each mahadasha is split into twelve equal antardashas, beginning with the sign after the
/// mahadasha sign and ending with the mahadasha sign itself, in the direction the 9th-sign rule gives for the mahadasha
/// sign (Rao's sub-period table: a mahadasha of N years has antardashas of N months).</item>
/// <item><b>Year.</b> 365.25 days, the same year as the Vimshottari and Yogini timelines.</item>
/// </list>
/// </remarks>
public static class CharaDasha
{
    /// <summary>Year length for Chara periods, held equal to the other systems.</summary>
    public const double DaysPerDashaYear = VimshottariDasha.DaysPerDashaYear;

    /// <summary>The twelve signs, in zodiacal order.</summary>
    private static readonly string[] Signs =
    [
        "Aries", "Taurus", "Gemini", "Cancer", "Leo", "Virgo",
        "Libra", "Scorpio", "Sagittarius", "Capricorn", "Aquarius", "Pisces"
    ];

    /// <summary>The twelve sign names, in zodiacal order.</summary>
    public static IReadOnlyList<string> SignNames { get; } = Signs;

    /// <summary>
    /// Builds an equal-duration sign progression: twelve periods of one year each, starting at
    /// <paramref name="startSignIndex"/>.
    /// </summary>
    /// <param name="startSignIndex">Zero-based sign index, 0 = Aries.</param>
    /// <param name="birthInstant">The instant the progression begins.</param>
    /// <param name="yearsPerSign">Duration of each sign, in dasha years. Equal by construction.</param>
    /// <returns>Twelve contiguous periods covering twelve signs.</returns>
    /// <remarks>
    /// Equal durations are a simplification, not the classical rule. It is exposed so the sign progression and instant
    /// arithmetic can be tested, and so a future variable-length implementation has a shape to replace.
    /// </remarks>
    public static IReadOnlyList<CharaPeriod> BuildSignProgression(int startSignIndex, Instant birthInstant,
        double yearsPerSign = 1.0)
    {
        if (startSignIndex is < 0 or > 11)
            throw new ArgumentOutOfRangeException(nameof(startSignIndex), startSignIndex,
                "Sign index must be between 0 and 11.");

        if (yearsPerSign <= 0)
            throw new ArgumentOutOfRangeException(nameof(yearsPerSign), yearsPerSign,
                "Sign duration must be positive.");

        var result = new List<CharaPeriod>(Signs.Length);
        var cursor = birthInstant;

        for (var step = 0; step < Signs.Length; step++)
        {
            var end = cursor + Duration.FromSeconds(yearsPerSign * DaysPerDashaYear * 86400.0);
            result.Add(new CharaPeriod(Signs[(startSignIndex + step) % Signs.Length], cursor, end));
            cursor = end;
        }

        return result;
    }

    /// <summary>The odd-footed (savya) signs: Aries, Taurus, Gemini, Libra, Scorpio, Sagittarius.</summary>
    public static bool IsSavya(int sign) => Wrap(sign) is 0 or 1 or 2 or 6 or 7 or 8;

    /// <summary>Whether the dasha sequence from <paramref name="lagnaSign"/> runs zodiacally: the 9th sign from it is savya.</summary>
    public static bool RunsDirect(int lagnaSign) => IsSavya(lagnaSign + 8);

    /// <summary>
    /// The first-cycle length of a sign's mahadasha, in years, from the signs of the nine grahas.
    /// </summary>
    /// <param name="sign">Zero-based dasha sign.</param>
    /// <param name="longitudeByGraha">Sidereal longitudes of the nine grahas (Rahu and Ketu are needed for Scorpio and
    /// Aquarius).</param>
    public static int RaoYears(int sign, IReadOnlyDictionary<string, double> longitudeByGraha)
    {
        ArgumentNullException.ThrowIfNull(longitudeByGraha);
        sign = Wrap(sign);
        var lord = LordOf(sign, longitudeByGraha);
        if (lord is null) return 12;

        var lordSign = SignOf(longitudeByGraha[lord]);
        if (lordSign == sign) return 12;

        var count = IsSavya(sign) ? ((lordSign - sign + 12) % 12) + 1 : ((sign - lordSign + 12) % 12) + 1;
        return count - 1;
    }

    /// <summary>
    /// The lord counted to for a sign, or null when both co-lords of Scorpio or Aquarius occupy it (a 12-year period).
    /// </summary>
    internal static string? LordOf(int sign, IReadOnlyDictionary<string, double> longitudeByGraha)
    {
        var (classical, node) = sign switch
        {
            7 => ("Mars", "Ketu"),
            10 => ("Saturn", "Rahu"),
            _ => (PlanetaryDignity.SignRuler(sign), (string?)null)
        };
        if (node is null) return classical;

        var classicalIn = SignOf(longitudeByGraha[classical]) == sign;
        var nodeIn = SignOf(longitudeByGraha[node]) == sign;
        if (classicalIn && nodeIn) return null;
        if (classicalIn) return node;
        if (nodeIn) return classical;
        return StrongerCoLord(classical, node, longitudeByGraha);
    }

    /// <summary>Rao's strength order for two co-lords both outside the sign: conjunctions, exaltation, advancement, then
    /// the classical lord.</summary>
    private static string StrongerCoLord(string classical, string node, IReadOnlyDictionary<string, double> longitudes)
    {
        int Conjoined(string graha) => longitudes.Count(pair =>
            pair.Key != graha && SignOf(pair.Value) == SignOf(longitudes[graha]));

        var byConjunction = Conjoined(classical).CompareTo(Conjoined(node));
        if (byConjunction != 0) return byConjunction > 0 ? classical : node;

        var classicalExalted = PlanetaryDignity.Of(classical, longitudes[classical]) == "Exalted";
        var nodeExalted = PlanetaryDignity.Of(node, longitudes[node]) == "Exalted";
        if (classicalExalted != nodeExalted) return classicalExalted ? classical : node;

        var classicalDegree = DegreeInSign(longitudes[classical]);
        var nodeDegree = DegreeInSign(longitudes[node]);
        return nodeDegree > classicalDegree ? node : classical;
    }

    /// <summary>
    /// K. N. Rao's Chara mahadashas from birth: two cycles of twelve signs (see the type remarks).
    /// </summary>
    /// <param name="lagnaSign">Zero-based sign of the natal ascendant.</param>
    /// <param name="longitudeByGraha">Sidereal longitudes of the nine grahas.</param>
    /// <param name="birthInstant">The instant the first period begins.</param>
    public static IReadOnlyList<CharaPeriod> BuildRaoMahadashas(int lagnaSign,
        IReadOnlyDictionary<string, double> longitudeByGraha, Instant birthInstant)
    {
        ArgumentNullException.ThrowIfNull(longitudeByGraha);
        string[] required = ["Sun", "Moon", "Mars", "Mercury", "Jupiter", "Venus", "Saturn", "Rahu", "Ketu"];
        var missing = required.Where(graha => !longitudeByGraha.ContainsKey(graha)).ToArray();
        if (missing.Length > 0)
            throw new ArgumentException("Chara dasha needs all nine grahas; missing " + string.Join(", ", missing) + ".",
                nameof(longitudeByGraha));

        var step = RunsDirect(lagnaSign) ? 1 : -1;
        var sequence = Enumerable.Range(0, 12).Select(index => Wrap(lagnaSign + (step * index))).ToArray();
        var firstCycle = sequence.Select(sign => RaoYears(sign, longitudeByGraha)).ToArray();

        var result = new List<CharaPeriod>(24);
        var cursor = birthInstant;
        foreach (var (sign, years) in sequence.Zip(firstCycle).Concat(sequence.Zip(firstCycle.Select(y => 12 - y))))
        {
            if (years == 0) continue;
            var end = cursor + YearsDuration(years);
            result.Add(new CharaPeriod(Signs[sign], cursor, end, years));
            cursor = end;
        }

        return result;
    }

    /// <summary>
    /// The twelve antardashas of one mahadasha: from the sign after it, in the direction the 9th-sign rule gives for the
    /// mahadasha sign, ending with the mahadasha sign itself; each one twelfth of the mahadasha.
    /// </summary>
    public static IReadOnlyList<CharaPeriod> BuildAntardashas(CharaPeriod mahadasha)
    {
        ArgumentNullException.ThrowIfNull(mahadasha);
        var sign = Array.IndexOf(Signs, mahadasha.Sign);
        if (sign < 0) throw new ArgumentException("Unknown sign.", nameof(mahadasha));

        var step = RunsDirect(sign) ? 1 : -1;
        var length = (mahadasha.EndUtc - mahadasha.StartUtc) / 12.0;
        var result = new List<CharaPeriod>(12);
        for (var index = 1; index <= 12; index++)
        {
            var start = mahadasha.StartUtc + (length * (index - 1));
            var end = index == 12 ? mahadasha.EndUtc : mahadasha.StartUtc + (length * index);
            result.Add(new CharaPeriod(Signs[Wrap(sign + (step * index))], start, end));
        }

        return result;
    }

    private static Duration YearsDuration(int years) => Duration.FromSeconds(years * DaysPerDashaYear * 86400.0);

    private static int SignOf(double longitude) => (int)Math.Floor(Normalize(longitude) / 30.0) % 12;

    private static double DegreeInSign(double longitude) => Normalize(longitude) % 30.0;

    private static double Normalize(double degrees)
    {
        var wrapped = degrees % 360.0;
        return wrapped < 0 ? wrapped + 360.0 : wrapped;
    }

    private static int Wrap(int sign) => ((sign % 12) + 12) % 12;

    /// <summary>The period containing the instant, or null when it lies outside the progression.</summary>
    public static CharaPeriod? PeriodAt(IReadOnlyList<CharaPeriod> periods, Instant at)
    {
        ArgumentNullException.ThrowIfNull(periods);

        foreach (var period in periods)
        {
            if (at >= period.StartUtc && at < period.EndUtc)
                return period;
        }

        return null;
    }
}

/// <summary>One sign period: an equal-duration progression period or, from <see cref="CharaDasha.BuildRaoMahadashas"/>, a
/// K. N. Rao Chara mahadasha of <paramref name="Years"/> years.</summary>
public sealed record CharaPeriod(string Sign, Instant StartUtc, Instant EndUtc, int Years = 0);
