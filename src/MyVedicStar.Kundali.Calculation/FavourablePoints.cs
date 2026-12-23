namespace MyVedicStar.Kundali.Calculation;

/// <summary>
/// Favourable points read from the Moon-sign (rashi) lord, the way almanac "lucky" tables per rashi are built: the
/// lord's weekday, number, colour, gem, direction and deity. Pinned in <c>AvakhadaTablesTests</c>; sources in
/// <c>docs/kundali/avakhada-tables.md</c>.
/// </summary>
/// <remarks>
/// <list type="bullet">
/// <item><b>Weekday</b>: the day each graha rules (Sunday Sun ... Saturday Saturn).</item>
/// <item><b>Colour</b> and <b>direction</b>: Brihat Jataka 2.5 - copper, white, blood-red, green, yellow, variegated,
/// black for Sun to Saturn; east Sun, south-east Venus, south Mars, west Saturn, north-west Moon, north Mercury,
/// north-east Jupiter. The Narada Purana gives the same colours. (Variant: many almanacs print white for Venus.)</item>
/// <item><b>Gem</b>: Phaladeepika 2.29 - ruby, pearl, coral, emerald, topaz (pushparaga, yellow sapphire), diamond,
/// sapphire (blue).</item>
/// <item><b>Deity</b>: BPHS 3.18 - Agni, Varuna, Subrahmanya, Vishnu, Indra, Shachi, Brahma.</item>
/// <item><b>Number</b>: the planetary numbers of Indian numerology (Cheiro, <i>Book of Numbers</i>): Sun 1, Moon 2,
/// Jupiter 3, Mercury 5, Venus 6, Saturn 8, Mars 9. (Variant: Sun 1 and 4, Moon 2 and 7.)</item>
/// </list>
/// </remarks>
public static class FavourablePoints
{
    /// <summary>Convention code: read from the Moon-sign lord.</summary>
    public const string Convention = "moon-sign-lord";

    /// <summary>One graha's attributes.</summary>
    public sealed record Points(string Lord, DayOfWeek Weekday, int Number, string Colour, string Gem,
        string Direction, string Deity);

    /// <summary>The seven sign lords, Sun first.</summary>
    public static readonly IReadOnlyList<Points> ByLord =
    [
        new("Sun", DayOfWeek.Sunday, 1, "Copper red", "Ruby", "East", "Agni"),
        new("Moon", DayOfWeek.Monday, 2, "White", "Pearl", "North-west", "Varuna"),
        new("Mars", DayOfWeek.Tuesday, 9, "Blood red", "Red coral", "South", "Subrahmanya"),
        new("Mercury", DayOfWeek.Wednesday, 5, "Green", "Emerald", "North", "Vishnu"),
        new("Jupiter", DayOfWeek.Thursday, 3, "Yellow", "Yellow sapphire", "North-east", "Indra"),
        new("Venus", DayOfWeek.Friday, 6, "Variegated", "Diamond", "South-east", "Shachi"),
        new("Saturn", DayOfWeek.Saturday, 8, "Black", "Blue sapphire", "West", "Brahma"),
    ];

    /// <summary>The points of a sign lord (Sun..Saturn).</summary>
    public static Points Of(string lord) =>
        ByLord.FirstOrDefault(p => p.Lord == lord) ?? throw new ArgumentOutOfRangeException(nameof(lord));

    /// <summary>The points of a zero-based Moon sign, read from its lord.</summary>
    public static Points ForMoonSign(int moonSign) => Of(PlanetaryDignity.SignRuler(moonSign));
}
