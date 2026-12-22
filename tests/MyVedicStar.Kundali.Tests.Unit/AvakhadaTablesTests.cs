using MyVedicStar.Kundali.Calculation;
using Xunit;

namespace MyVedicStar.Kundali.Tests.Unit;

/// <summary>
/// Pins every Avakhada table added in rule set avakhada-bphs-3 (Paya, Yunja, the 108 name syllables, favourable points
/// and the Ghatak chakra) cell by cell against the sources in docs/kundali/avakhada-tables.md, and checks each is
/// internally consistent with the vocabularies the rest of the engine uses. A change here is a rules-version bump.
/// </summary>
public sealed class AvakhadaTablesTests
{
    private static readonly string[] Signs =
    [
        "Aries", "Taurus", "Gemini", "Cancer", "Leo", "Virgo", "Libra", "Scorpio", "Sagittarius", "Capricorn",
        "Aquarius", "Pisces"
    ];

    // ---- Paya --------------------------------------------------------------------------------------------------

    [Theory]
    [InlineData(1, "Gold"), InlineData(6, "Gold"), InlineData(11, "Gold")]
    [InlineData(2, "Silver"), InlineData(5, "Silver"), InlineData(9, "Silver")]
    [InlineData(3, "Copper"), InlineData(7, "Copper"), InlineData(10, "Copper")]
    [InlineData(4, "Iron"), InlineData(8, "Iron"), InlineData(12, "Iron")]
    public void Paya_by_the_moons_house_from_the_lagna(int house, string paya) =>
        Assert.Equal(paya, AvakhadaTables.PayaOfHouse(house));

    [Fact]
    public void The_moons_house_is_counted_from_the_lagna_inclusively()
    {
        Assert.Equal(1, AvakhadaTables.MoonHouse(3, 3));
        Assert.Equal(3, AvakhadaTables.MoonHouse(3, 1));
        Assert.Equal(12, AvakhadaTables.MoonHouse(0, 1));
        Assert.Equal(7, AvakhadaTables.MoonHouse(9, 3));
    }

    [Fact]
    public void Paya_by_nakshatra_is_3_3_12_9_from_revati()
    {
        string[] gold = ["Revati", "Ashwini", "Bharani"];
        string[] iron = ["Krittika", "Rohini", "Mrigashira"];
        for (var n = 1; n <= 27; n++)
        {
            var name = Avakhada.Nakshatras[n - 1];
            var expected = gold.Contains(name) ? "Gold"
                : iron.Contains(name) ? "Iron"
                : n is >= 6 and <= 17 ? "Silver" // Ardra .. Anuradha
                : "Copper"; // Jyeshtha .. Uttara Bhadrapada
            Assert.Equal(expected, AvakhadaTables.PayaOfNakshatra(n));
        }

        Assert.Equal([3, 12, 9, 3], AvakhadaTables.PayaValues
            .Select(v => AvakhadaTables.PayaByNakshatra.Count(p => p == v)).ToArray());
    }

    // ---- Yunja -------------------------------------------------------------------------------------------------

    [Fact]
    public void Yunja_is_6_12_9_purva_from_revati_madhya_from_ardra_para_from_jyeshtha()
    {
        Assert.Equal(27, AvakhadaTables.YunjaByNakshatra.Count);
        for (var n = 1; n <= 27; n++)
        {
            var expected = n is 27 or <= 5 ? "Purva" : n <= 17 ? "Madhya" : "Para";
            Assert.Equal(expected, AvakhadaTables.YunjaOf(n));
        }

        // Paya-by-nakshatra and Yunja share the same partition boundaries (Ardra, Jyeshtha).
        for (var n = 1; n <= 27; n++)
            Assert.Equal(AvakhadaTables.YunjaOf(n) == "Purva",
                AvakhadaTables.PayaOfNakshatra(n) is "Gold" or "Iron");
    }

    // ---- Namakshar ---------------------------------------------------------------------------------------------

    public static TheoryData<int, string> Syllables => new()
    {
        { 1, "Chu Che Cho La" }, { 2, "Li Lu Le Lo" }, { 3, "A I U E" }, { 4, "O Va Vi Vu" }, { 5, "Ve Vo Ka Ki" },
        { 6, "Ku Gha Nga Chha" }, { 7, "Ke Ko Ha Hi" }, { 8, "Hu He Ho Da" }, { 9, "Di Du De Do" },
        { 10, "Ma Mi Mu Me" }, { 11, "Mo Ta Ti Tu" }, { 12, "Te To Pa Pi" }, { 13, "Pu Sha Na Tha" },
        { 14, "Pe Po Ra Ri" }, { 15, "Ru Re Ro Ta" }, { 16, "Ti Tu Te To" }, { 17, "Na Ni Nu Ne" },
        { 18, "No Ya Yi Yu" }, { 19, "Ye Yo Bha Bhi" }, { 20, "Bhu Dha Pha Dha" }, { 21, "Bhe Bho Ja Ji" },
        { 22, "Khi Khu Khe Kho" }, { 23, "Ga Gi Gu Ge" }, { 24, "Go Sa Si Su" }, { 25, "Se So Da Di" },
        { 26, "Du Tha Jha Nya" }, { 27, "De Do Cha Chi" },
    };

    public static TheoryData<int, string> Devanagari => new()
    {
        { 1, "चू चे चो ला" }, { 2, "ली लू ले लो" }, { 3, "अ ई उ ए" }, { 4, "ओ वा वी वू" }, { 5, "वे वो का की" },
        { 6, "कू घ ङ छ" }, { 7, "के को हा ही" }, { 8, "हू हे हो डा" }, { 9, "डी डू डे डो" }, { 10, "मा मी मू मे" },
        { 11, "मो टा टी टू" }, { 12, "टे टो पा पी" }, { 13, "पू ष ण ठ" }, { 14, "पे पो रा री" },
        { 15, "रू रे रो ता" }, { 16, "ती तू ते तो" }, { 17, "ना नी नू ने" }, { 18, "नो या यी यू" },
        { 19, "ये यो भा भी" }, { 20, "भू धा फा ढा" }, { 21, "भे भो जा जी" }, { 22, "खी खू खे खो" },
        { 23, "गा गी गू गे" }, { 24, "गो सा सी सू" }, { 25, "से सो दा दी" }, { 26, "दू थ झ ञ" },
        { 27, "दे दो चा ची" },
    };

    [Theory]
    [MemberData(nameof(Syllables))]
    public void Every_pada_has_its_transliterated_syllable(int nakshatra, string padas) =>
        Assert.Equal(padas.Split(' '), Enumerable.Range(1, 4)
            .Select(pada => AvakhadaTables.NamaksharOf(nakshatra, pada).Latin).ToArray());

    [Theory]
    [MemberData(nameof(Devanagari))]
    public void Every_pada_has_its_devanagari_syllable(int nakshatra, string padas) =>
        Assert.Equal(padas.Split(' '), Enumerable.Range(1, 4)
            .Select(pada => AvakhadaTables.NamaksharOf(nakshatra, pada).Devanagari).ToArray());

    [Fact]
    public void The_syllable_table_is_complete_and_its_108_devanagari_syllables_are_distinct()
    {
        Assert.Equal(27, AvakhadaTables.Namakshar.Count);
        Assert.All(AvakhadaTables.Namakshar, row => Assert.Equal(4, row.Count));
        var all = AvakhadaTables.Namakshar.SelectMany(row => row).ToArray();
        Assert.Equal(108, all.Select(s => s.Devanagari).Distinct(StringComparer.Ordinal).Count());
        Assert.All(all, s => Assert.False(string.IsNullOrWhiteSpace(s.Latin)));
    }

    [Fact]
    public void A_longitude_reads_the_syllable_of_its_pada()
    {
        // Synthetic: 101.5 degrees is Pushya pada 3; 0.1 degrees Ashwini pada 1; 359.9 Revati pada 4.
        Assert.Equal("Ho", Syllable(101.5));
        Assert.Equal("Chu", Syllable(0.1));
        Assert.Equal("Chi", Syllable(359.9));

        static string Syllable(double longitude)
        {
            var position = Avakhada.NakshatraOf(longitude);
            return AvakhadaTables.NamaksharOf(position.Number, position.Pada).Latin;
        }
    }

    // ---- Favourable points ------------------------------------------------------------------------------------

    [Theory]
    [InlineData("Sun", DayOfWeek.Sunday, 1, "Copper red", "Ruby", "East", "Agni")]
    [InlineData("Moon", DayOfWeek.Monday, 2, "White", "Pearl", "North-west", "Varuna")]
    [InlineData("Mars", DayOfWeek.Tuesday, 9, "Blood red", "Red coral", "South", "Subrahmanya")]
    [InlineData("Mercury", DayOfWeek.Wednesday, 5, "Green", "Emerald", "North", "Vishnu")]
    [InlineData("Jupiter", DayOfWeek.Thursday, 3, "Yellow", "Yellow sapphire", "North-east", "Indra")]
    [InlineData("Venus", DayOfWeek.Friday, 6, "Variegated", "Diamond", "South-east", "Shachi")]
    [InlineData("Saturn", DayOfWeek.Saturday, 8, "Black", "Blue sapphire", "West", "Brahma")]
    public void Favourable_points_of_each_sign_lord(string lord, DayOfWeek day, int number, string colour, string gem,
        string direction, string deity) =>
        Assert.Equal(new FavourablePoints.Points(lord, day, number, colour, gem, direction, deity),
            FavourablePoints.Of(lord));

    [Fact]
    public void Favourable_points_follow_the_moon_sign_lord_for_all_twelve_signs()
    {
        for (var sign = 0; sign < 12; sign++)
            Assert.Equal(PlanetaryDignity.SignRuler(sign), FavourablePoints.ForMoonSign(sign).Lord);
        Assert.Equal(7, FavourablePoints.ByLord.Select(p => p.Weekday).Distinct().Count());
        Assert.Equal(7, FavourablePoints.ByLord.Select(p => p.Direction).Distinct().Count());
    }

    // ---- Ghatak chakra ----------------------------------------------------------------------------------------

    public static TheoryData<int, string> GhatakRows => new()
    {
        { 0, "Kartika|Nanda|Sunday|Magha|Vishkambha|Bava|1|Aries|Aries|Aries|Libra" },
        { 1, "Margashirsha|Purna|Saturday|Hasta|Shukla|Shakuni|4|Virgo|Sagittarius|Taurus|Scorpio" },
        { 2, "Ashadha|Bhadra|Monday|Swati|Parigha|Kaulava|3|Aquarius|Sagittarius|Cancer|Capricorn" },
        { 3, "Pausha|Bhadra|Wednesday|Anuradha|Vyaghata|Naga|1|Leo|Pisces|Libra|Aries" },
        { 4, "Jyeshtha|Jaya|Saturday|Mula|Dhriti|Bava|1|Capricorn|Scorpio|Capricorn|Cancer" },
        { 5, "Bhadrapada|Purna|Saturday|Shravana|Shukla|Kaulava|1|Gemini|Scorpio|Pisces|Virgo" },
        { 6, "Magha|Rikta|Thursday|Shatabhisha|Shukla|Taitila|4|Sagittarius|Pisces|Virgo|Pisces" },
        { 7, "Ashwina|Nanda|Friday|Revati|Vyatipata|Gara|1|Taurus|Sagittarius|Scorpio|Taurus" },
        { 8, "Shravana|Jaya|Friday|Bharani|Vajra|Taitila|1|Pisces|Virgo|Sagittarius|Gemini" },
        { 9, "Vaishakha|Rikta|Tuesday|Rohini|Vaidhriti|Shakuni|4|Leo|Scorpio|Aquarius|Leo" },
        { 10, "Chaitra|Jaya|Thursday|Ardra|Ganda|Kimstughna|3|Sagittarius|Gemini|Gemini|Sagittarius" },
        { 11, "Phalguna|Purna|Friday|Ashlesha|Vajra|Chatushpada|4|Aquarius|Aquarius|Leo|Aquarius" },
    };

    [Theory]
    [MemberData(nameof(GhatakRows))]
    public void Ghatak_row_for_each_moon_sign(int moonSign, string expected)
    {
        var r = GhatakChakra.For(moonSign);
        var actual = string.Join('|', r.Month, r.TithiGroup, r.Weekday, r.Nakshatra, r.Yoga, r.Karana, r.Prahar,
            Signs[r.MoonSignMale], Signs[r.MoonSignFemale], Signs[r.LagnaSameSex], Signs[r.LagnaOppositeSex]);
        Assert.Equal(expected, actual);
    }

    [Fact]
    public void The_ghatak_table_is_complete_and_uses_the_engines_vocabularies()
    {
        Assert.Equal(12, GhatakChakra.Rows.Count);
        // Every lunar month is ghataka for exactly one Moon sign.
        Assert.Equal(GhatakChakra.Months.OrderBy(m => m), GhatakChakra.Rows.Select(r => r.Month).OrderBy(m => m));
        var karanas = Enumerable.Range(1, 60).Select(BirthDetails.KaranaName).ToHashSet(StringComparer.Ordinal);
        Assert.All(GhatakChakra.Rows, row =>
        {
            Assert.Contains(row.Nakshatra, Avakhada.Nakshatras);
            Assert.Contains(row.Yoga, BirthDetails.YogaNames);
            Assert.Contains(row.Karana, karanas);
            Assert.Contains(row.TithiGroup, GhatakChakra.TithiGroups);
            Assert.InRange(row.Prahar, 1, 8);
            Assert.All(new[] { row.MoonSignMale, row.MoonSignFemale, row.LagnaSameSex, row.LagnaOppositeSex },
                sign => Assert.InRange(sign, 0, 11));
        });
    }

    [Theory]
    [InlineData("Nanda", new[] { 1, 6, 11 })]
    [InlineData("Bhadra", new[] { 2, 7, 12 })]
    [InlineData("Jaya", new[] { 3, 8, 13 })]
    [InlineData("Rikta", new[] { 4, 9, 14 })]
    [InlineData("Purna", new[] { 5, 10, 15 })]
    public void Tithi_groups_are_the_five_nanda_classes(string group, int[] tithis) =>
        Assert.Equal(tithis, GhatakChakra.TithisOf(group));

    [Fact]
    public void Compute_carries_every_table_for_a_synthetic_moon()
    {
        // Synthetic: Moon 101.5 (Cancer, Pushya 3), Lagna 45 (Taurus) -> Moon in the 3rd house.
        var r = Avakhada.Compute(101.5, 357.2, 21.0, 45.0);
        Assert.Equal(("Copper", "Silver", "Madhya", "Ho"), (r.Paya, r.PayaByNakshatra, r.Yunja, r.Namakshar.Latin));
        Assert.Equal("Moon", r.Favourable.Lord);
        Assert.Equal("Pausha", r.Ghatak.Month);
        Assert.Null(Avakhada.Compute(101.5, 357.2, 21.0, null).Paya);
    }
}
