namespace MyVedicStar.Kundali.Shared;

/// <summary>The Atmakaraka the Karakamsa is taken from. <c>DegreesInSign</c> is the ranking degree (for Rahu in the
/// eight-karaka scheme, 30 minus his degrees).</summary>
public sealed record KundaliAtmakaraka(string Planet, double DegreesInSign);

/// <summary>One Arudha pada. <c>Pada</c> is <c>A1</c>..<c>A12</c>; A12 is the Upapada (UL).</summary>
/// <param name="Exception">True when the pada fell in the house itself or the 7th from it and was moved.</param>
public sealed record KundaliArudhaPada(string Pada, int House, string Sign, string Lord, bool Exception);

/// <summary>A sign-based chart: one entry per sign from Aries, and the sign treated as the first house.</summary>
public sealed record KundaliSignChart(IReadOnlyList<KundaliChartHouse> Houses, string? AscendantSign);

/// <summary>
/// Jaimini section: the Atmakaraka under the requested Chara karaka scheme (the Karakas section's codes), the Karakamsa, the Karakamsa chart (Rashi placements with the
/// Karakamsa as first house), the Swamsa chart (Navamsa placements with the Karakamsa as first house), and the Arudha
/// padas with their chart. Empty with an <see cref="Unsupported"/> entry when the ascendant or a graha is withheld.
/// </summary>
public sealed record KundaliJaiminiSection(
    string KarakaScheme,
    string PadaRules,
    KundaliAtmakaraka? Atmakaraka,
    string? KarakamsaSign,
    KundaliSignChart? KarakamsaChart,
    KundaliSignChart? SwamsaChart,
    IReadOnlyList<KundaliArudhaPada> ArudhaPadas,
    KundaliSignChart? ArudhaChart,
    IReadOnlyList<KundaliUnsupportedField> Unsupported);

/// <summary>One upagraha. <c>Basis</c> is <c>sun</c> (derived from the Sun) or <c>time</c> (from the birth time).</summary>
public sealed record KundaliUpagraha(string Name, string Basis, double Longitude, string Sign, decimal DegreeWithinSign,
    string Nakshatra, int Pada);

/// <summary>
/// Upagrahas section: the five Sun-based upagrahas and Gulika and Mandi, with a Rashi chart placing them beside the
/// grahas. The time-based pair is withheld, with <see cref="TimeBasedReason"/>, when they cannot be cast.
/// </summary>
public sealed record KundaliUpagrahasSection(
    string Rules,
    IReadOnlyList<KundaliUpagraha> Upagrahas,
    string? TimeBasedReason,
    KundaliSignChart? Chart,
    IReadOnlyList<KundaliUnsupportedField> Unsupported);

/// <summary>Statements of the rules the Jaimini and upagraha sections were computed under.</summary>
public static class KundaliSpecialPointsConventions
{
    public const string PadaRules =
        "A pada falling in the house itself moves to the 10th from it, and one in the 7th moves to the 4th; for Scorpio and Aquarius the stronger of the two lords is used.";

    public const string UpagrahaRules =
        "Dhuma to Upaketu are counted from the Sun; Gulika is the ascendant at the start of Saturn's eighth part of the day or night; Mandi is the ascendant at the weekday's fixed ghati after sunrise or sunset.";
}
