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
    /// aspects raise the 4th/8th of Mars (+15 in 90-120 and 210-240) and the 5th/9th of Jupiter (+30 in 120-150 and
    /// 240-270); on those arcs the ordinary value falls from 45 (Mars) or 30 (Jupiter) at the exact angle, so the sum
    /// peaks at the full 60 there and never exceeds it.
    /// <para><b>Saturn's 3rd (60-90) is not additive.</b> The 10th is like the others: +45 on 270-300, where the
    /// ordinary value falls from 15, so the sum falls 60 to 45. On 60-90 the ordinary value <i>rises</i> 15 to 45, so
    /// "+45" reached 90 virupas (production showed 69.23 at d = 69.23), beyond the 60 that BPHS 26.2-5 calls a full
    /// drishti. On that arc Saturn takes BPHS 26.10's own value (R. Santhanam's translation: "if the sum is above 2
    /// Rasis, the degrees etc. be halved and deducted from 60"): 60-(d-60)/2. It is full at the exact 3rd, falls to 45
    /// where it meets the ordinary table at 90, mirrors the 10th's 60-to-45 slope, and never exceeds 60.</para>
    /// <para><b>Why not the rest of BPHS 26.9-10.</b> Read literally, those verses also rewrite Saturn on 30-60
    /// (2(d-30)), 240-270 and 270-300 (2(300-d)). Applying them breaks both published worked examples this rule is
    /// validated against (Raman's Sun Drik 15.86 became 5.93; Jain's Mars Drik -5.10 became +4.94), so on those arcs
    /// the convention of Raman's "Graha and Bhava Balas" stands. Neither example has Saturn 60-90 degrees behind a
    /// planet, so the 60-90 change leaves both reproduced unchanged.</para>
    /// </remarks>
    public static double Value(string aspecting, double fromLongitude, double toLongitude)
    {
        var d = KundaliEngine.Normalize(toLongitude - fromLongitude);
        if (aspecting == "Saturn" && SaturnSpecial(d) is { } saturn)
            return saturn;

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
            "Saturn" when d is >= 270.0 and < 300.0 => 45.0,
            _ => 0.0
        };
    }

    /// <summary>Saturn's own drishti on its 3rd-house arc (BPHS 26.10); null elsewhere.</summary>
    private static double? SaturnSpecial(double d) => d switch
    {
        >= 60.0 and < 90.0 => 60.0 - ((d - 60.0) / 2.0),
        _ => null
    };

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
