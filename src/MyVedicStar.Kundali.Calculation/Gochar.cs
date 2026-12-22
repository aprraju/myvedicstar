namespace MyVedicStar.Kundali.Calculation;

/// <summary>One graha's transit (gochar) placement, read against the natal chart.</summary>
/// <param name="Graha">Graha name.</param>
/// <param name="Longitude">Sidereal longitude at the transit instant.</param>
/// <param name="Sign">Zero-based sign index (0 = Aries).</param>
/// <param name="Nakshatra">Zero-based nakshatra index (0 = Ashwini).</param>
/// <param name="Pada">Quarter of the nakshatra, 1-4.</param>
/// <param name="IsRetrograde">The provider's motion verdict at the instant.</param>
/// <param name="HouseFromLagna">Whole-sign house counted from the natal ascendant's sign; null when the ascendant is
/// withheld.</param>
/// <param name="HouseFromMoon">Whole-sign house counted from the natal Moon's sign (the classical gochar frame).</param>
public sealed record GocharPlacement(string Graha, double Longitude, int Sign, int Nakshatra, int Pada,
    bool IsRetrograde, int? HouseFromLagna, int HouseFromMoon);

/// <summary>Tarabala: the transit Moon's nakshatra counted from the janma (natal Moon) nakshatra.</summary>
/// <param name="Position">1-9: Janma, Sampat, Vipat, Kshema, Pratyak, Sadhana, Naidhana, Mitra, Parama Mitra.</param>
/// <param name="Quality">One of <see cref="Gochar.Qualities"/>.</param>
public sealed record TaraBalaResult(int JanmaNakshatra, int TransitNakshatra, int Position, string Name,
    string Quality);

/// <summary>Chandrabala: the transit Moon's whole-sign house from the natal Moon.</summary>
public sealed record ChandraBalaResult(int HouseFromMoon, bool Favourable);

/// <summary>
/// Gochar (transit) placements read against the natal chart, with Tarabala and Chandrabala for the transit Moon.
/// </summary>
/// <remarks>
/// <para><b>Houses.</b> Whole-sign, the owner-approved frame used everywhere else in the module: house n is the n-th sign
/// counted from the natal ascendant's sign (from Lagna) or from the natal Moon's sign (from Moon, the classical gochar
/// reference - Phaladeepika ch. 26).</para>
/// <para><b>Tarabala.</b> Count from the janma nakshatra to the transit Moon's nakshatra, inclusive, and reduce by
/// nines: 1 Janma, 2 Sampat, 3 Vipat, 4 Kshema, 5 Pratyak, 6 Sadhana, 7 Naidhana, 8 Mitra, 9 Parama Mitra. Vipat,
/// Pratyak and Naidhana are unfavourable, Janma is mixed and the rest favourable (B.V. Raman, "Muhurtha", the
/// Tarabala chapter). The same inclusive count and classification as the MyVedicDay muhurta engine's TaraBala.</para>
/// <para><b>Chandrabala.</b> The transit Moon is favourable in the 1st, 3rd, 6th, 7th, 10th and 11th signs from the
/// natal Moon and unfavourable elsewhere (Raman, "Muhurtha", Chandrabala).</para>
/// </remarks>
public static class Gochar
{
    /// <summary>Identifies the rule set, so a later change of classification is visible rather than silent.</summary>
    public const string RulesVersion = "gochar-raman-1";

    /// <summary>Tara names by position (index 0 = position 1).</summary>
    public static readonly IReadOnlyList<string> TaraNames =
        ["Janma", "Sampat", "Vipat", "Kshema", "Pratyak", "Sadhana", "Naidhana", "Mitra", "Parama Mitra"];

    /// <summary>The Tara quality vocabulary.</summary>
    public static class Qualities
    {
        public const string Favourable = "favourable";
        public const string Mixed = "mixed";
        public const string Unfavourable = "unfavourable";
    }

    private const double NakshatraSpan = 360.0 / 27.0;

    /// <summary>Houses from the natal Moon in which the transit Moon gives Chandrabala.</summary>
    private static readonly int[] ChandraBalaHouses = [1, 3, 6, 7, 10, 11];

    /// <summary>Places one transiting graha against the natal frame.</summary>
    public static GocharPlacement Place(string graha, double longitude, bool isRetrograde,
        double? natalAscendantLongitude, double natalMoonLongitude)
    {
        var normalized = KundaliEngine.Normalize(longitude);
        var sign = KundaliEngine.SignOf(normalized);
        var nakshatra = NakshatraOf(normalized);
        var pada = (int)Math.Floor((normalized - (nakshatra * NakshatraSpan)) / (NakshatraSpan / 4.0)) + 1;
        return new GocharPlacement(graha, normalized, sign, nakshatra, Math.Clamp(pada, 1, 4), isRetrograde,
            natalAscendantLongitude is { } ascendant ? HouseFrom(KundaliEngine.SignOf(ascendant), sign) : null,
            HouseFrom(KundaliEngine.SignOf(natalMoonLongitude), sign));
    }

    /// <summary>Tarabala of the transit Moon for a native whose janma nakshatra holds the natal Moon.</summary>
    public static TaraBalaResult Tara(double natalMoonLongitude, double transitMoonLongitude)
    {
        var janma = NakshatraOf(natalMoonLongitude);
        var transit = NakshatraOf(transitMoonLongitude);
        var position = ((transit - janma + 27) % 27 % 9) + 1;
        var quality = position switch
        {
            1 => Qualities.Mixed,
            3 or 5 or 7 => Qualities.Unfavourable,
            _ => Qualities.Favourable,
        };
        return new TaraBalaResult(janma, transit, position, TaraNames[position - 1], quality);
    }

    /// <summary>Chandrabala of the transit Moon.</summary>
    public static ChandraBalaResult ChandraBala(double natalMoonLongitude, double transitMoonLongitude)
    {
        var house = HouseFrom(KundaliEngine.SignOf(natalMoonLongitude), KundaliEngine.SignOf(transitMoonLongitude));
        return new ChandraBalaResult(house, ChandraBalaHouses.Contains(house));
    }

    /// <summary>Zero-based nakshatra index of a sidereal longitude.</summary>
    public static int NakshatraOf(double longitude) =>
        Math.Clamp((int)Math.Floor(KundaliEngine.Normalize(longitude) / NakshatraSpan), 0, 26);

    /// <summary>Whole-sign house of <paramref name="sign"/> counted from <paramref name="fromSign"/>, 1-12.</summary>
    public static int HouseFrom(int fromSign, int sign) => ((sign - fromSign + 12) % 12) + 1;
}
