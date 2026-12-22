namespace MyVedicStar.Kundali.Calculation;

/// <summary>
/// The Avakhada tables that printed almanacs disagree on - Paya, Yunja and the name syllable (Namakshar) - each read by
/// one stated convention. Every table is pinned in <c>AvakhadaTablesTests</c>; the sources and the variants not chosen
/// are recorded in <c>docs/kundali/avakhada-tables.md</c>.
/// </summary>
/// <remarks>
/// <para><b>Paya by the Moon's house from the Lagna</b> (<see cref="PayaHouseConvention"/>): Moon in house 1, 6 or 11
/// is Gold (Swarna), 2, 5 or 9 Silver (Rajata), 3, 7 or 10 Copper (Tamra), 4, 8 or 12 Iron (Loha), whole-sign houses
/// of the rashi chart (not Chalit). This is the rule that every source checked agrees on: Future Point's Hindi article
/// on Paya (futurepointindia.com), Bhagwat Darshan's "Kundli Paya vichar" (2025), Vastu Tapeshwar's "Paya vichar",
/// AnytimeAstro and LivePanditji's Paya pages.</para>
/// <para><b>Paya by the Moon's nakshatra</b> (<see cref="PayaNakshatraConvention"/>): Revati, Ashwini, Bharani Gold;
/// Krittika, Rohini, Mrigashira Iron; Ardra to Anuradha (12) Silver; Jyeshtha to Uttara Bhadrapada (9) Copper - the
/// 3/3/12/9 split given by Bhagwat Darshan and borne out by the two worked Avakahada examples of Pragya Panchang
/// (panchang.karmkandsikhen.in: Krittika pada 4 and Mrigashira pada 4 both Loha). Variant not chosen: Future Point
/// lists a 6/10/9/2 split (Ashwini-Mrigashira and Revati Gold, Ardra-Swati Silver, Vishakha-Shatabhisha Copper,
/// Purva and Uttara Bhadrapada Iron).</para>
/// <para><b>Yunja</b> (<see cref="YunjaConvention"/>): Purva (purva-bhaga) for the six nakshatras Revati to Mrigashira,
/// Madhya for the twelve from Ardra to Anuradha, Para (antya) for the nine from Jyeshtha to Uttara Bhadrapada - the same
/// 6/12/9 partition. Checked against Pragya Panchang's examples (Krittika, Mrigashira: purva-bhaga) and the OnlineJyotish
/// sample report (Uttara Bhadrapada: Antya; and Pushya: Madhya). Variants not chosen: a plain 9/9/9 split from Ashwini,
/// and a pada-based split, both seen only in unsourced code.</para>
/// <para><b>Namakshar</b> (<see cref="NamaksharConvention"/>): the 108 Avakahada syllables (4 per nakshatra) as printed
/// in Hindi Panchangs, cross-checked against the Wikipedia "Nakshatra" pada table, Chanderprabha's nakshatra table and
/// LivePanditji's Avakahada page. Choices where they differ: Purva Phalguni pada 1 is Mo (मो), not No; Shravana is
/// Khi, Khu, Khe, Kho (खी खू खे खो), the 27-nakshatra reading with Abhijit's Ju, Je, Jo, Kha kept out (variant: Ju,
/// Je, Jo, Gha); Uttara Bhadrapada pada 4 is Nya (ञ) as in OnlineJyotish's Hindi lesson (variants: Tra, Da, Na).</para>
/// </remarks>
public static class AvakhadaTables
{
    /// <summary>Convention code: Paya by the Moon's whole-sign house from the Lagna.</summary>
    public const string PayaHouseConvention = "moon-house-from-lagna";

    /// <summary>Convention code: Paya by the Moon's nakshatra, 3/3/12/9 from Revati.</summary>
    public const string PayaNakshatraConvention = "nakshatra-3-3-12-9";

    /// <summary>Convention code: Yunja by the Moon's nakshatra, 6/12/9 from Revati.</summary>
    public const string YunjaConvention = "nakshatra-6-12-9";

    /// <summary>Convention code: the 108 Avakahada syllables.</summary>
    public const string NamaksharConvention = "avakahada-syllables";

    /// <summary>The four Paya metals.</summary>
    public static readonly IReadOnlyList<string> PayaValues = ["Gold", "Silver", "Copper", "Iron"];

    /// <summary>The three Yunja parts.</summary>
    public static readonly IReadOnlyList<string> YunjaValues = ["Purva", "Madhya", "Para"];

    // House 1..12 -> Paya.
    private static readonly string[] PayaByHouse =
        ["Gold", "Silver", "Copper", "Iron", "Silver", "Gold", "Copper", "Iron", "Silver", "Copper", "Gold", "Iron"];

    /// <summary>Paya per nakshatra, Ashwini first (index 0).</summary>
    public static readonly IReadOnlyList<string> PayaByNakshatra =
    [
        "Gold", "Gold", "Iron", "Iron", "Iron", // Ashwini, Bharani, Krittika, Rohini, Mrigashira
        "Silver", "Silver", "Silver", "Silver", "Silver", "Silver", // Ardra .. Purva Phalguni
        "Silver", "Silver", "Silver", "Silver", "Silver", "Silver", // Uttara Phalguni .. Anuradha
        "Copper", "Copper", "Copper", "Copper", "Copper", "Copper", // Jyeshtha .. Dhanishta
        "Copper", "Copper", "Copper", // Shatabhisha, Purva Bhadrapada, Uttara Bhadrapada
        "Gold", // Revati
    ];

    /// <summary>Yunja per nakshatra, Ashwini first (index 0).</summary>
    public static readonly IReadOnlyList<string> YunjaByNakshatra =
    [
        "Purva", "Purva", "Purva", "Purva", "Purva", // Ashwini .. Mrigashira
        "Madhya", "Madhya", "Madhya", "Madhya", "Madhya", "Madhya", // Ardra .. Purva Phalguni
        "Madhya", "Madhya", "Madhya", "Madhya", "Madhya", "Madhya", // Uttara Phalguni .. Anuradha
        "Para", "Para", "Para", "Para", "Para", "Para", // Jyeshtha .. Dhanishta
        "Para", "Para", "Para", // Shatabhisha, Purva Bhadrapada, Uttara Bhadrapada
        "Purva", // Revati
    ];

    /// <summary>One name syllable: transliteration and Devanagari.</summary>
    public sealed record Syllable(string Latin, string Devanagari);

    /// <summary>The 27 x 4 Avakahada syllables, Ashwini pada 1 first.</summary>
    public static readonly IReadOnlyList<IReadOnlyList<Syllable>> Namakshar =
    [
        Row(("Chu", "चू"), ("Che", "चे"), ("Cho", "चो"), ("La", "ला")), // Ashwini
        Row(("Li", "ली"), ("Lu", "लू"), ("Le", "ले"), ("Lo", "लो")), // Bharani
        Row(("A", "अ"), ("I", "ई"), ("U", "उ"), ("E", "ए")), // Krittika
        Row(("O", "ओ"), ("Va", "वा"), ("Vi", "वी"), ("Vu", "वू")), // Rohini
        Row(("Ve", "वे"), ("Vo", "वो"), ("Ka", "का"), ("Ki", "की")), // Mrigashira
        Row(("Ku", "कू"), ("Gha", "घ"), ("Nga", "ङ"), ("Chha", "छ")), // Ardra
        Row(("Ke", "के"), ("Ko", "को"), ("Ha", "हा"), ("Hi", "ही")), // Punarvasu
        Row(("Hu", "हू"), ("He", "हे"), ("Ho", "हो"), ("Da", "डा")), // Pushya
        Row(("Di", "डी"), ("Du", "डू"), ("De", "डे"), ("Do", "डो")), // Ashlesha
        Row(("Ma", "मा"), ("Mi", "मी"), ("Mu", "मू"), ("Me", "मे")), // Magha
        Row(("Mo", "मो"), ("Ta", "टा"), ("Ti", "टी"), ("Tu", "टू")), // Purva Phalguni
        Row(("Te", "टे"), ("To", "टो"), ("Pa", "पा"), ("Pi", "पी")), // Uttara Phalguni
        Row(("Pu", "पू"), ("Sha", "ष"), ("Na", "ण"), ("Tha", "ठ")), // Hasta
        Row(("Pe", "पे"), ("Po", "पो"), ("Ra", "रा"), ("Ri", "री")), // Chitra
        Row(("Ru", "रू"), ("Re", "रे"), ("Ro", "रो"), ("Ta", "ता")), // Swati
        Row(("Ti", "ती"), ("Tu", "तू"), ("Te", "ते"), ("To", "तो")), // Vishakha
        Row(("Na", "ना"), ("Ni", "नी"), ("Nu", "नू"), ("Ne", "ने")), // Anuradha
        Row(("No", "नो"), ("Ya", "या"), ("Yi", "यी"), ("Yu", "यू")), // Jyeshtha
        Row(("Ye", "ये"), ("Yo", "यो"), ("Bha", "भा"), ("Bhi", "भी")), // Mula
        Row(("Bhu", "भू"), ("Dha", "धा"), ("Pha", "फा"), ("Dha", "ढा")), // Purva Ashadha
        Row(("Bhe", "भे"), ("Bho", "भो"), ("Ja", "जा"), ("Ji", "जी")), // Uttara Ashadha
        Row(("Khi", "खी"), ("Khu", "खू"), ("Khe", "खे"), ("Kho", "खो")), // Shravana
        Row(("Ga", "गा"), ("Gi", "गी"), ("Gu", "गू"), ("Ge", "गे")), // Dhanishta
        Row(("Go", "गो"), ("Sa", "सा"), ("Si", "सी"), ("Su", "सू")), // Shatabhisha
        Row(("Se", "से"), ("So", "सो"), ("Da", "दा"), ("Di", "दी")), // Purva Bhadrapada
        Row(("Du", "दू"), ("Tha", "थ"), ("Jha", "झ"), ("Nya", "ञ")), // Uttara Bhadrapada
        Row(("De", "दे"), ("Do", "दो"), ("Cha", "चा"), ("Chi", "ची")), // Revati
    ];

    /// <summary>The Moon's whole-sign house counted from the Lagna, 1..12.</summary>
    public static int MoonHouse(int moonSign, int lagnaSign) => ((((moonSign - lagnaSign) % 12) + 12) % 12) + 1;

    /// <summary>Paya for the Moon's whole-sign house from the Lagna (1..12).</summary>
    public static string PayaOfHouse(int house) =>
        house is >= 1 and <= 12 ? PayaByHouse[house - 1] : throw new ArgumentOutOfRangeException(nameof(house));

    /// <summary>Paya by nakshatra number (1 = Ashwini).</summary>
    public static string PayaOfNakshatra(int nakshatra) => PayaByNakshatra[Index(nakshatra)];

    /// <summary>Yunja by nakshatra number (1 = Ashwini).</summary>
    public static string YunjaOf(int nakshatra) => YunjaByNakshatra[Index(nakshatra)];

    /// <summary>Name syllable by nakshatra number (1 = Ashwini) and pada (1..4).</summary>
    public static Syllable NamaksharOf(int nakshatra, int pada) =>
        pada is >= 1 and <= 4 ? Namakshar[Index(nakshatra)][pada - 1] : throw new ArgumentOutOfRangeException(nameof(pada));

    private static int Index(int nakshatra) =>
        nakshatra is >= 1 and <= 27 ? nakshatra - 1 : throw new ArgumentOutOfRangeException(nameof(nakshatra));

    private static Syllable[] Row(params (string Latin, string Devanagari)[] padas) =>
        padas.Select(p => new Syllable(p.Latin, p.Devanagari)).ToArray();
}
