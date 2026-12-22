namespace MyVedicStar.Kundali.Calculation;

/// <summary>
/// Degree-based aspect strength (drishti) and the chart-dependent benefic/malefic nature that Paksha Bala, Drik Bala
/// and Bhava Drishti Bala share.
/// </summary>
/// <remarks>
/// <para><b>Why degree-based and not whole-sign.</b> The owner-approved whole-sign aspect default governs which signs a
/// planet aspects in the chart and yoga sections. Drik Bala is a different quantity: BPHS 26 (Graha Drishti) and 27.19
/// measure an aspect's <i>strength</i> in virupas from the exact angular distance, and B.V. Raman's "Graha and Bhava
/// Balas" (Drik Bala chapter) tabulates the same piecewise rule. A whole-sign +/-1 rupa per aspect - the previous
/// implementation - is not that quantity and could swing a total by four rupas.</para>
/// </remarks>
internal static class ShadbalaDrishti
{
    /// <summary>
    /// Strength (virupas, 0-60) of the aspect cast by <paramref name="aspecting"/> at <paramref name="fromLongitude"/>
    /// on the point at <paramref name="toLongitude"/>.
    /// </summary>
    /// <remarks>
    /// Angle d = target - aspecting, measured forward (BPHS 26; Raman's drishti table): 0-30: 0; 30-60: (d-30)/2;
    /// 60-90: d-45; 90-120: (120-d)/2+30; 120-150: 150-d; 150-180: 2(d-150); 180-300: (300-d)/2; 300-360: 0. Special
    /// aspects raise the 4th/8th of Mars (+15 in 90-120 and 210-240), the 5th/9th of Jupiter (+30 in 120-150 and
    /// 240-270) and the 3rd/10th of Saturn (+45 in 60-90 and 270-300), so each reaches the full 60 at its exact angle.
    /// </remarks>
    public static double Value(string aspecting, double fromLongitude, double toLongitude)
    {
        var d = KundaliEngine.Normalize(toLongitude - fromLongitude);
        var value = d switch
        {
            < 30.0 => 0.0,
            < 60.0 => (d - 30.0) / 2.0,
            < 90.0 => d - 45.0,
            < 120.0 => ((120.0 - d) / 2.0) + 30.0,
            < 150.0 => 150.0 - d,
            < 180.0 => 2.0 * (d - 150.0),
            < 300.0 => (300.0 - d) / 2.0,
            _ => 0.0
        };

        return value + aspecting switch
        {
            "Mars" when d is >= 90.0 and < 120.0 or >= 210.0 and < 240.0 => 15.0,
            "Jupiter" when d is >= 120.0 and < 150.0 or >= 240.0 and < 270.0 => 30.0,
            "Saturn" when d is >= 60.0 and < 90.0 or >= 270.0 and < 300.0 => 45.0,
            _ => 0.0
        };
    }

    /// <summary>
    /// True when the planet acts as a benefic in this chart.
    /// </summary>
    /// <remarks>
    /// Jupiter and Venus are always benefic; the Sun, Mars and Saturn always malefic (BPHS 34). The Moon is benefic
    /// while waxing (Moon - Sun elongation below 180 degrees) and malefic while waning. Mercury takes the nature of the
    /// planets it is conjoined with by sign: benefic when alone or with more benefics, malefic with more malefics, and
    /// on a tie the nearer planet in longitude decides (B.V. Raman, Hindu Predictive Astrology; V.P. Jain, Shadbala and
    /// Bhavabala). Rahu and Ketu are not scored in Shadbala and do not take part.
    /// </remarks>
    public static bool IsBenefic(string planet, IReadOnlyDictionary<string, double> longitudes) => planet switch
    {
        "Jupiter" or "Venus" => true,
        "Sun" or "Mars" or "Saturn" => false,
        "Moon" => IsWaxingMoon(longitudes),
        "Mercury" => IsMercuryBenefic(longitudes),
        _ => throw new ArgumentException($"'{planet}' is not a scored Shadbala planet.", nameof(planet))
    };

    /// <summary>True when the Moon is waxing (Shukla paksha).</summary>
    public static bool IsWaxingMoon(IReadOnlyDictionary<string, double> longitudes) =>
        KundaliEngine.Normalize(longitudes["Moon"] - longitudes["Sun"]) < 180.0;

    private static bool IsMercuryBenefic(IReadOnlyDictionary<string, double> longitudes)
    {
        var mercury = longitudes["Mercury"];
        var sign = KundaliEngine.SignOf(mercury);
        var companions = new[] { "Sun", "Moon", "Mars", "Jupiter", "Venus", "Saturn" }
            .Where(other => KundaliEngine.SignOf(longitudes[other]) == sign)
            .Select(other => (Planet: other, Benefic: IsBenefic(other, longitudes)))
            .ToArray();

        var benefics = companions.Count(companion => companion.Benefic);
        var malefics = companions.Length - benefics;
        if (benefics != malefics)
            return benefics > malefics;
        if (companions.Length == 0)
            return true;

        var nearest = companions.MinBy(companion =>
            PlanetaryDignity.AngularSeparation(longitudes[companion.Planet], mercury));
        return nearest.Benefic;
    }
}
