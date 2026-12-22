namespace MyVedicStar.Kundali.Calculation;

/// <summary>
/// Tajika (annual-chart) rules: aspects and relationships, the Hadda and Tajika Drekkana tables, Pancha-vargiya bala,
/// and the selection of the lord of the year (Varsheshwara). Pure: longitudes in, verdicts out.
/// </summary>
/// <remarks>
/// <para><b>Source.</b> Every table and rule here follows Tajika Neelakanthi as set out in K. S. Charak, <i>A Textbook of
/// Varshaphala</i> (UMA Publications, 3rd ed.): chapter I (Tajika aspects and relationships), chapter VI (Pancha-vargiya
/// bala, tables VI-3, VI-4, VI-6, VI-8) and chapter VII (the five office-bearers, table VII-1, and the method of
/// selection). The book's worked example (the annual chart of 20 August 1984, tables VI-5 to VI-10) is reproduced by the
/// unit tests to the third decimal it prints.</para>
/// <para>Only the seven classical grahas take part: the nodes own no sign, Hadda or Tajika Drekkana and are never an
/// office-bearer.</para>
/// </remarks>
public static class Tajika
{
    /// <summary>The seven grahas that take part in Pancha-vargiya bala and the year-lord selection.</summary>
    public static readonly IReadOnlyList<string> Grahas = ["Sun", "Moon", "Mars", "Mercury", "Jupiter", "Venus", "Saturn"];

    /// <summary>Mutual relationship of two grahas in the annual chart (Charak ch. I), decided by position, not by nature.</summary>
    public static class Relations
    {
        public const string Own = "own";
        public const string Friend = "friend";
        public const string Neutral = "neutral";
        public const string Enemy = "enemy";
    }

    /// <summary>The house of <paramref name="toSign"/> counted from <paramref name="fromSign"/>, 1..12.</summary>
    public static int HouseFrom(int fromSign, int toSign) => ((Wrap(toSign) - Wrap(fromSign) + 12) % 12) + 1;

    /// <summary>
    /// Whether a graha in <paramref name="fromSign"/> casts a Tajika aspect on <paramref name="toSign"/>.
    /// </summary>
    /// <remarks>Charak ch. I: friendly aspects fall on the 3rd, 5th, 9th and 11th; inimical ones on the 1st (conjunction),
    /// 4th, 7th and 10th; the 2nd, 6th, 8th and 12th receive none. The set is symmetric, so the aspect is mutual. Judged by
    /// whole sign, as Charak decides the year lord ("Mars is placed in lagna while the Sun aspects the lagna from the tenth
    /// house"); the Deeptamsha orbs are used only for Ithasala.</remarks>
    public static bool Aspects(int fromSign, int toSign) => HouseFrom(fromSign, toSign) is not (2 or 6 or 8 or 12);

    /// <summary>The Tajika relationship of two grahas placed in the given signs (Charak table VI-2).</summary>
    public static string RelationBetween(int signA, int signB) => HouseFrom(signA, signB) switch
    {
        3 or 5 or 9 or 11 => Relations.Friend,
        1 or 4 or 7 or 10 => Relations.Enemy,
        _ => Relations.Neutral
    };

    /// <summary>
    /// The Hadda (Tajika term) table, Charak table VI-4: per sign, the five lords in order with the degrees each spans.
    /// </summary>
    /// <remarks>This is the Egyptian-terms table; every row sums to 30 degrees, which a unit test asserts.</remarks>
    private static readonly (string Lord, int Degrees)[][] HaddaTable =
    [
        [("Jupiter", 6), ("Venus", 6), ("Mercury", 8), ("Mars", 5), ("Saturn", 5)],     // Aries
        [("Venus", 8), ("Mercury", 6), ("Jupiter", 8), ("Saturn", 5), ("Mars", 3)],     // Taurus
        [("Mercury", 6), ("Jupiter", 6), ("Venus", 5), ("Mars", 7), ("Saturn", 6)],     // Gemini
        [("Mars", 7), ("Venus", 6), ("Mercury", 6), ("Jupiter", 7), ("Saturn", 4)],     // Cancer
        [("Jupiter", 6), ("Venus", 5), ("Saturn", 7), ("Mercury", 6), ("Mars", 6)],     // Leo
        [("Mercury", 7), ("Venus", 10), ("Jupiter", 4), ("Mars", 7), ("Saturn", 2)],    // Virgo
        [("Saturn", 6), ("Mercury", 8), ("Jupiter", 7), ("Venus", 7), ("Mars", 2)],     // Libra
        [("Mars", 7), ("Venus", 4), ("Mercury", 8), ("Jupiter", 5), ("Saturn", 6)],     // Scorpio
        [("Jupiter", 12), ("Venus", 5), ("Mercury", 4), ("Saturn", 5), ("Mars", 4)],    // Sagittarius
        [("Mercury", 7), ("Jupiter", 7), ("Venus", 8), ("Saturn", 4), ("Mars", 4)],     // Capricorn
        [("Mercury", 7), ("Venus", 6), ("Jupiter", 7), ("Mars", 5), ("Saturn", 5)],     // Aquarius
        [("Venus", 12), ("Jupiter", 4), ("Mercury", 3), ("Mars", 9), ("Saturn", 2)]     // Pisces
    ];

    /// <summary>Every Hadda row, for the table tests.</summary>
    internal static IReadOnlyList<(string Lord, int Degrees)[]> HaddaRows => HaddaTable;

    /// <summary>The Hadda lord at a sidereal longitude. A boundary degree belongs to the later Hadda.</summary>
    public static string HaddaLordAt(double siderealLongitude)
    {
        var (sign, degree) = SignAndDegree(siderealLongitude);
        var start = 0;
        foreach (var (lord, span) in HaddaTable[sign])
        {
            if (degree < start + span) return lord;
            start += span;
        }

        return HaddaTable[sign][^1].Lord;
    }

    /// <summary>The Chaldean order the Tajika Drekkana lords follow (Charak table VI-6).</summary>
    private static readonly string[] ChaldeanOrder = ["Mars", "Sun", "Venus", "Mercury", "Moon", "Saturn", "Jupiter"];

    /// <summary>
    /// The Tajika Drekkana lord at a sidereal longitude: the 36 decans run through the Chaldean order from Mars (the first
    /// decan of Aries), so the first decans of successive signs are Mars, Mercury, Jupiter, Venus, Saturn, Sun, Moon...
    /// as Charak states. Peculiar to Pancha-vargiya bala; not the Parashari drekkana.
    /// </summary>
    public static string DrekkanaLordAt(double siderealLongitude)
    {
        var decan = (int)Math.Floor(Normalize(siderealLongitude) / 10.0) % 36;
        return ChaldeanOrder[decan % ChaldeanOrder.Length];
    }

    /// <summary>
    /// The Tri-rashi pati, Charak table VII-1: by the Varsha lagna sign and whether the return falls by day.
    /// </summary>
    private static readonly (string Day, string Night)[] TriRashiTable =
    [
        ("Sun", "Jupiter"), ("Venus", "Moon"), ("Saturn", "Mercury"), ("Venus", "Mars"),
        ("Jupiter", "Sun"), ("Moon", "Venus"), ("Mercury", "Saturn"), ("Mars", "Venus"),
        ("Saturn", "Saturn"), ("Mars", "Mars"), ("Jupiter", "Jupiter"), ("Moon", "Moon")
    ];

    /// <summary>The Tri-rashi pati for a Varsha lagna sign (0 = Aries) and day/night return.</summary>
    public static string TriRashiPati(int varshaLagnaSign, bool dayReturn) =>
        dayReturn ? TriRashiTable[Wrap(varshaLagnaSign)].Day : TriRashiTable[Wrap(varshaLagnaSign)].Night;

    /// <summary>
    /// Whether the return falls by day: the Sun above the horizon. On the ecliptic the horizon meets the zodiac at the
    /// ascendant and the descendant, so the Sun is up exactly when it lies in the half from the descendant forward to the
    /// ascendant (houses 7 to 12 by degree). Geometric centre of the Sun, no refraction; the instant of sunrise counts as
    /// day, the instant of sunset as night.
    /// </summary>
    public static bool IsDayReturn(double sunLongitude, double ascendantLongitude)
    {
        var offset = Normalize(sunLongitude - ascendantLongitude);
        return offset == 0 || offset > 180.0;
    }

    /// <summary>Deeptamsha (orb) per graha, Charak table X-1.</summary>
    public static double Deeptamsha(string graha) => graha switch
    {
        "Sun" => 15, "Moon" => 12, "Mars" => 8, "Mercury" => 7, "Jupiter" => 9, "Venus" => 7, "Saturn" => 9,
        _ => throw new ArgumentOutOfRangeException(nameof(graha), graha, "No Deeptamsha for this body.")
    };

    /// <summary>
    /// Vartamana (applying) Ithasala of the Moon with another graha (Charak ch. X): mutual Tajika aspect, the Moon - the
    /// fastest graha - at fewer degrees within its sign than the other, and the gap within the mean of the two
    /// Deeptamshas. Equal degrees (a Poorna Ithasala) count. The Rashyanta variants are not applied.
    /// </summary>
    public static bool MoonIthasala(double moonLongitude, string graha, double grahaLongitude)
    {
        var (moonSign, moonDegree) = SignAndDegree(moonLongitude);
        var (sign, degree) = SignAndDegree(grahaLongitude);
        if (!Aspects(moonSign, sign) || moonDegree > degree) return false;
        return degree - moonDegree <= (Deeptamsha("Moon") + Deeptamsha(graha)) / 2.0;
    }

    internal static (int Sign, double Degree) SignAndDegree(double longitude)
    {
        var normalized = Normalize(longitude);
        var sign = (int)Math.Floor(normalized / 30.0) % 12;
        return (sign, normalized - (sign * 30.0));
    }

    internal static int SignOf(double longitude) => SignAndDegree(longitude).Sign;

    internal static double Normalize(double degrees)
    {
        var wrapped = degrees % 360.0;
        return wrapped < 0 ? wrapped + 360.0 : wrapped;
    }

    private static int Wrap(int sign) => ((sign % 12) + 12) % 12;
}

/// <summary>
/// Pancha-vargiya bala: the five-fold Tajika strength, expressed as Vishwa bala (VB, 0..20 units).
/// </summary>
/// <remarks>
/// <para>Charak ch. VI. Full strength is 30 units in the own sign (Kshetra), 20 at deep exaltation (Uchcha), 15 in the own
/// Hadda, 10 in the own Tajika Drekkana and 5 in the own Navamsa. Outside the own varga a component is reduced to
/// three-quarters with a friend, one-half with a neutral and one-quarter with an enemy (table VI-3), the relationship
/// being the Tajika one between the graha and the varga's lord as they lie in the annual chart. Uchcha bala is the arc
/// from the debilitation point (opposite deep exaltation, from <see cref="PlanetaryDignity.DeepExaltationLongitude"/>)
/// divided by 9. VB is the sum divided by 4.</para>
/// <para>Values are kept as decimals. Charak works in units and sixtieths, truncating sub-units, so the book's figures
/// can sit up to 0.005 below the decimal value; the tests allow exactly that.</para>
/// </remarks>
public static class PanchaVargiyaBala
{
    /// <summary>One graha's five components and its Vishwa bala, in units.</summary>
    public sealed record Strength(string Graha, double Kshetra, double Uchcha, double Hadda, double Drekkana,
        double Navamsa)
    {
        public double Total => Kshetra + Uchcha + Hadda + Drekkana + Navamsa;
        public double VishwaBala => Total / 4.0;
    }

    private const double KshetraFull = 30, HaddaFull = 15, DrekkanaFull = 10, NavamsaFull = 5, UchchaFull = 20;

    /// <summary>
    /// The strength of every one of the seven grahas. <paramref name="longitudeByGraha"/> must carry all seven, because
    /// each relationship is read from the varga lord's own position.
    /// </summary>
    public static IReadOnlyDictionary<string, Strength> Compute(IReadOnlyDictionary<string, double> longitudeByGraha)
    {
        ArgumentNullException.ThrowIfNull(longitudeByGraha);
        var missing = Tajika.Grahas.Where(graha => !longitudeByGraha.ContainsKey(graha)).ToArray();
        if (missing.Length > 0)
            throw new ArgumentException("Pancha-vargiya bala needs all seven grahas; missing " +
                string.Join(", ", missing) + ".", nameof(longitudeByGraha));

        return Tajika.Grahas.ToDictionary(graha => graha, graha => Of(graha, longitudeByGraha),
            StringComparer.Ordinal);
    }

    private static Strength Of(string graha, IReadOnlyDictionary<string, double> longitudes)
    {
        var longitude = longitudes[graha];
        var sign = Tajika.SignOf(longitude);

        double Varga(string lord, double full) => full * Fraction(graha, sign, lord, longitudes);

        return new Strength(graha,
            Varga(PlanetaryDignity.SignRuler(sign), KshetraFull),
            Uchcha(graha, longitude),
            Varga(Tajika.HaddaLordAt(longitude), HaddaFull),
            Varga(Tajika.DrekkanaLordAt(longitude), DrekkanaFull),
            Varga(PlanetaryDignity.SignRuler(DivisionalCharts.SignIn(9, longitude)), NavamsaFull));
    }

    /// <summary>Table VI-3: own 1, friend 3/4, neutral 1/2, enemy 1/4 of the varga's full strength.</summary>
    private static double Fraction(string graha, int sign, string lord, IReadOnlyDictionary<string, double> longitudes)
    {
        if (string.Equals(graha, lord, StringComparison.Ordinal)) return 1.0;
        return Tajika.RelationBetween(sign, Tajika.SignOf(longitudes[lord])) switch
        {
            Tajika.Relations.Friend => 0.75,
            Tajika.Relations.Neutral => 0.5,
            _ => 0.25
        };
    }

    /// <summary>Arc from the debilitation point, in [0, 180], over 9: 20 units at deep exaltation, 0 at debilitation.</summary>
    private static double Uchcha(string graha, double longitude)
    {
        var exaltation = PlanetaryDignity.DeepExaltationLongitude(graha)
                         ?? throw new InvalidOperationException($"No exaltation point for {graha}.");
        return PlanetaryDignity.AngularSeparation(longitude, exaltation + 180.0) * UchchaFull / 180.0;
    }
}

/// <summary>
/// The lord of the year (Varsheshwara / Varshesha), chosen from the five office-bearers by Tajika Neelakanthi's method
/// as Charak sets it out in chapter VII.
/// </summary>
/// <remarks>
/// <para><b>Office-bearers.</b> Muntha pati (lord of the Muntha sign), Janma lagna pati, Varsha lagna pati, Tri-rashi pati
/// (<see cref="Tajika.TriRashiPati"/>) and Dina-ratri pati (lord of the Sun's sign by day, of the Moon's sign by night). One
/// graha may hold several portfolios.</para>
/// <para><b>Selection, in order.</b></para>
/// <list type="number">
/// <item>If every office-bearer is below 5 units of VB, the Muntha lord (Charak 4(b)).</item>
/// <item>Only office-bearers that aspect the Varsha lagna qualify; if none does, the Muntha lord (4(a)). Friendly and
/// inimical aspects count alike (Charak ii).</item>
/// <item>The strongest qualifying office-bearer by VB, compared to the third decimal as Charak recommends; equal VB goes
/// to the one holding more portfolios (rule 3); still equal, the Muntha lord (4(c)).</item>
/// <item>The Moon is passed over (Charak, "The Moon as the year lord") unless (a) Cancer rises with the Moon in it and the
/// Moon is the strongest office-bearer, or (b) the Moon is the strongest office-bearer, aspects the lagna, the return is by
/// night and the Moon is the Tri-rashi pati. Passed over, the next qualifying office-bearer takes the year; if there is
/// none, the strongest graha in Ithasala with the Moon; failing that, the lord of the Moon's sign.</item>
/// </list>
/// <para>The minority views Charak lists under 5 (Varsha lagna lord, or Dina-ratri pati, as fallbacks) are not used.</para>
/// </remarks>
public static class Varsheshwara
{
    /// <summary>Office codes, in the order Charak lists them.</summary>
    public static class Offices
    {
        public const string MunthaPati = "muntha-pati";
        public const string JanmaLagnaPati = "janma-lagna-pati";
        public const string VarshaLagnaPati = "varsha-lagna-pati";
        public const string TriRashiPati = "tri-rashi-pati";
        public const string DinaRatriPati = "dina-ratri-pati";
    }

    /// <summary>Which rule decided the year lord. Stable codes; persisted callers may bind to them.</summary>
    public static class Rules
    {
        public const string StrongestAspecting = "strongest-aspecting";
        public const string MorePortfolios = "more-portfolios";
        public const string MoonPassedOver = "moon-passed-over";
        public const string MoonIthasala = "moon-ithasala";
        public const string MoonSignLord = "moon-sign-lord";
        public const string MunthaLordNoAspect = "muntha-lord-no-aspect";
        public const string MunthaLordWeak = "muntha-lord-weak";
        public const string MunthaLordTie = "muntha-lord-tie";
    }

    /// <summary>VB below which an office-bearer is weak (Charak 4(b)).</summary>
    public const double WeakThreshold = 5.0;

    /// <summary>One office and its holder.</summary>
    public sealed record OfficeBearer(string Office, string Graha);

    /// <summary>The selection, with everything it was decided from, so the verdict can be checked rather than trusted.</summary>
    public sealed record Result(
        string YearLord,
        string Rule,
        bool DayReturn,
        IReadOnlyList<OfficeBearer> OfficeBearers,
        IReadOnlyDictionary<string, PanchaVargiyaBala.Strength> Strengths);

    /// <summary>Selects the lord of the year.</summary>
    /// <param name="natalAscendantSign">Zero-based sign of the natal ascendant.</param>
    /// <param name="munthaSign">Zero-based Muntha sign.</param>
    /// <param name="annualAscendantLongitude">Sidereal ascendant at the solar return.</param>
    /// <param name="longitudeByGraha">Sidereal longitudes of the seven grahas at the return.</param>
    public static Result Select(int natalAscendantSign, int munthaSign, double annualAscendantLongitude,
        IReadOnlyDictionary<string, double> longitudeByGraha)
    {
        var strengths = PanchaVargiyaBala.Compute(longitudeByGraha);
        var lagna = Tajika.SignOf(annualAscendantLongitude);
        var day = Tajika.IsDayReturn(longitudeByGraha["Sun"], annualAscendantLongitude);
        var munthaLord = PlanetaryDignity.SignRuler(munthaSign);

        OfficeBearer[] offices =
        [
            new(Offices.MunthaPati, munthaLord),
            new(Offices.JanmaLagnaPati, PlanetaryDignity.SignRuler(natalAscendantSign)),
            new(Offices.VarshaLagnaPati, PlanetaryDignity.SignRuler(lagna)),
            new(Offices.TriRashiPati, Tajika.TriRashiPati(lagna, day)),
            new(Offices.DinaRatriPati,
                PlanetaryDignity.SignRuler(Tajika.SignOf(longitudeByGraha[day ? "Sun" : "Moon"])))
        ];

        Result Decided(string lord, string rule) => new(lord, rule, day, offices, strengths);

        var candidates = offices.GroupBy(office => office.Graha, StringComparer.Ordinal)
            .Select(group => (Graha: group.Key, Portfolios: group.Count(), Vb: Rounded(strengths[group.Key])))
            .OrderByDescending(candidate => candidate.Vb)
            .ThenByDescending(candidate => candidate.Portfolios)
            .ToArray();

        if (candidates.All(candidate => candidate.Vb < WeakThreshold))
            return Decided(munthaLord, Rules.MunthaLordWeak);

        var aspecting = candidates
            .Where(candidate => Tajika.Aspects(Tajika.SignOf(longitudeByGraha[candidate.Graha]), lagna))
            .ToArray();
        if (aspecting.Length == 0)
            return Decided(munthaLord, Rules.MunthaLordNoAspect);

        var top = aspecting[0];
        if (aspecting.Length > 1 && aspecting[1].Vb == top.Vb && aspecting[1].Portfolios == top.Portfolios)
            return Decided(munthaLord, Rules.MunthaLordTie);

        var rule = aspecting.Length > 1 && aspecting[1].Vb == top.Vb ? Rules.MorePortfolios : Rules.StrongestAspecting;
        if (top.Graha != "Moon" || MoonMayRule(candidates, lagna, day, longitudeByGraha))
            return Decided(top.Graha, rule);

        if (aspecting.Length > 1)
            return Decided(aspecting[1].Graha, Rules.MoonPassedOver);

        var moon = longitudeByGraha["Moon"];
        var ithasala = Tajika.Grahas
            .Where(graha => graha != "Moon" && Tajika.MoonIthasala(moon, graha, longitudeByGraha[graha]))
            .OrderByDescending(graha => Rounded(strengths[graha]))
            .FirstOrDefault();
        return ithasala is not null
            ? Decided(ithasala, Rules.MoonIthasala)
            : Decided(PlanetaryDignity.SignRuler(Tajika.SignOf(moon)), Rules.MoonSignLord);
    }

    /// <summary>Charak's two special circumstances in which the Moon may hold the year.</summary>
    private static bool MoonMayRule((string Graha, int Portfolios, double Vb)[] candidates, int lagna, bool day,
        IReadOnlyDictionary<string, double> longitudeByGraha)
    {
        var strongest = candidates[0].Graha == "Moon";
        var moonSign = Tajika.SignOf(longitudeByGraha["Moon"]);
        var cancerRisingWithMoon = lagna == 3 && moonSign == 3;
        var nightTriRashi = !day && Tajika.TriRashiPati(lagna, day) == "Moon" && Tajika.Aspects(moonSign, lagna);
        return strongest && (cancerRisingWithMoon || nightTriRashi);
    }

    private static double Rounded(PanchaVargiyaBala.Strength strength) =>
        Math.Round(strength.VishwaBala, 3, MidpointRounding.AwayFromZero);
}
