namespace MyVedicStar.Kundali.Calculation;

/// <summary>
/// The Ghatak (Ghata) chakra: for each Moon sign, the month, tithis, weekday, nakshatra, yoga, karana, prahara and signs
/// held malefic (ghataka) for the native. Pinned in <c>AvakhadaTablesTests</c>; sources and variants are recorded in
/// <c>docs/kundali/avakhada-tables.md</c>.
/// </summary>
/// <remarks>
/// <para><b>Sources.</b> Month, tithi group, weekday, nakshatra, yoga, karana, prahara and the male/female ghata
/// Chandra: the table Sharatchandra Chattopadhyay prints in <i>Antim Parichay</i>, quoting Shridhar Shivlal (as
/// transcribed on Sanjay Prabhakaran's "Jyotish Notes and Thoughts", 2013); cross-checked row by row against
/// AstroVachmi's Ghat Chakra table, Sanjay Prabhakaran's 2025 "Ghaata Chakra" table, and the Pisces row of
/// OnlineJyotish's sample report. Lagna (same sex / opposite sex): Sanjay Rath's Ghatak chakra (same 2013 post), whose
/// Moon column agrees with the male ghata Chandra above in all twelve rows.</para>
/// <para><b>Choices where the sources differ.</b> Prahara for Cancer, Leo and Virgo is 1 (AstroVachmi and the 2025
/// table; the Antim Parichay transcription reads 5). Pisces prahara 4 (three sources; the 2025 table reads 6). Taurus
/// and Virgo yoga Shukla (two sources; the 2025 table reads Sukarma and Shubha). Gemini karana Kaulava and Aquarius
/// Kimstughna (two sources; the 2025 table reads Chatushpada and Vanija).</para>
/// </remarks>
public static class GhatakChakra
{
    /// <summary>Convention code for this table.</summary>
    public const string Convention = "ghata-chakra";

    /// <summary>The twelve lunar months from Chaitra.</summary>
    public static readonly IReadOnlyList<string> Months =
    [
        "Chaitra", "Vaishakha", "Jyeshtha", "Ashadha", "Shravana", "Bhadrapada", "Ashwina", "Kartika",
        "Margashirsha", "Pausha", "Magha", "Phalguna"
    ];

    /// <summary>The five tithi groups (Nanda 1-6-11 ... Purna 5-10-15).</summary>
    public static readonly IReadOnlyList<string> TithiGroups = ["Nanda", "Bhadra", "Jaya", "Rikta", "Purna"];

    /// <summary>One Moon sign's row.</summary>
    /// <param name="TithiGroup">Nanda, Bhadra, Jaya, Rikta or Purna.</param>
    /// <param name="MoonSignMale">Ghata Chandra for a man (zero-based sign).</param>
    /// <param name="MoonSignFemale">Ghata Chandra for a woman (zero-based sign).</param>
    /// <param name="LagnaSameSex">Ghataka Lagna of the same sex (zero-based sign).</param>
    /// <param name="LagnaOppositeSex">Ghataka Lagna of the opposite sex (zero-based sign).</param>
    public sealed record Row(
        string Month,
        string TithiGroup,
        DayOfWeek Weekday,
        string Nakshatra,
        string Yoga,
        string Karana,
        int Prahar,
        int MoonSignMale,
        int MoonSignFemale,
        int LagnaSameSex,
        int LagnaOppositeSex)
    {
        /// <summary>The three tithi numbers (within a paksha) of <see cref="TithiGroup"/>.</summary>
        public IReadOnlyList<int> Tithis => TithisOf(TithiGroup);
    }

    private const int Aries = 0, Taurus = 1, Gemini = 2, Cancer = 3, Leo = 4, Virgo = 5, Libra = 6, Scorpio = 7,
        Sagittarius = 8, Capricorn = 9, Aquarius = 10, Pisces = 11;

    /// <summary>The rows, Aries Moon first.</summary>
    public static readonly IReadOnlyList<Row> Rows =
    [
        new("Kartika", "Nanda", DayOfWeek.Sunday, "Magha", "Vishkambha", "Bava", 1, Aries, Aries, Aries, Libra),
        new("Margashirsha", "Purna", DayOfWeek.Saturday, "Hasta", "Shukla", "Shakuni", 4, Virgo, Sagittarius, Taurus,
            Scorpio),
        new("Ashadha", "Bhadra", DayOfWeek.Monday, "Swati", "Parigha", "Kaulava", 3, Aquarius, Sagittarius, Cancer,
            Capricorn),
        new("Pausha", "Bhadra", DayOfWeek.Wednesday, "Anuradha", "Vyaghata", "Naga", 1, Leo, Pisces, Libra, Aries),
        new("Jyeshtha", "Jaya", DayOfWeek.Saturday, "Mula", "Dhriti", "Bava", 1, Capricorn, Scorpio, Capricorn,
            Cancer),
        new("Bhadrapada", "Purna", DayOfWeek.Saturday, "Shravana", "Shukla", "Kaulava", 1, Gemini, Scorpio, Pisces,
            Virgo),
        new("Magha", "Rikta", DayOfWeek.Thursday, "Shatabhisha", "Shukla", "Taitila", 4, Sagittarius, Pisces, Virgo,
            Pisces),
        new("Ashwina", "Nanda", DayOfWeek.Friday, "Revati", "Vyatipata", "Gara", 1, Taurus, Sagittarius, Scorpio,
            Taurus),
        new("Shravana", "Jaya", DayOfWeek.Friday, "Bharani", "Vajra", "Taitila", 1, Pisces, Virgo, Sagittarius,
            Gemini),
        new("Vaishakha", "Rikta", DayOfWeek.Tuesday, "Rohini", "Vaidhriti", "Shakuni", 4, Leo, Scorpio, Aquarius,
            Leo),
        new("Chaitra", "Jaya", DayOfWeek.Thursday, "Ardra", "Ganda", "Kimstughna", 3, Sagittarius, Gemini, Gemini,
            Sagittarius),
        new("Phalguna", "Purna", DayOfWeek.Friday, "Ashlesha", "Vajra", "Chatushpada", 4, Aquarius, Aquarius, Leo,
            Aquarius),
    ];

    /// <summary>The row for a zero-based Moon sign.</summary>
    public static Row For(int moonSign) => Rows[((moonSign % 12) + 12) % 12];

    /// <summary>The tithi numbers of a group: Nanda 1, 6, 11; Bhadra 2, 7, 12; ... Purna 5, 10, 15.</summary>
    public static IReadOnlyList<int> TithisOf(string group)
    {
        var first = TithiGroups.ToList().IndexOf(group) + 1;
        return first == 0 ? throw new ArgumentOutOfRangeException(nameof(group)) : [first, first + 5, first + 10];
    }
}
