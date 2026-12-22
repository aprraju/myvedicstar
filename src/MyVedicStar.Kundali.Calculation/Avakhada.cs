namespace MyVedicStar.Kundali.Calculation;

/// <summary>
/// The Avakhada chakra: the classical birth-identity table read from the Moon's sign and nakshatra (and the Lagna).
/// </summary>
/// <remarks>
/// <para><b>Sources, per attribute.</b></para>
/// <list type="bullet">
/// <item><b>Tatva</b>: BPHS ch. 4 slokas 6-24 (Santhanam), which names the element of every sign.</item>
/// <item><b>Varna</b> and <b>Vashya</b>: <see cref="RashiClasses"/>, the same table Ashtakoota scores with (BPHS 4 for
/// varna; the koota classes of Muhurta Chintamani, Vivaha 23, with the half-sign rule, for vashya).</item>
/// <item><b>Yoni, Gana, Nadi</b>: the nakshatra tables the Ashtakoota section scores with (one table, never two).</item>
/// <item><b>Nakshatra lord</b>: the Vimshottari order (BPHS 46), Ketu from Ashwini.</item>
/// </list>
/// <para><b>Withheld, not guessed.</b> Paya, Yunja and the name syllable (Namakshar) have competing tables in the
/// literature and no source checked in here; they are reported as unavailable with
/// <see cref="NoCitedSource"/> rather than filled from one of them.</para>
/// </remarks>
public static class Avakhada
{
    /// <summary>Identifies these tables. A table edit is a version bump.</summary>
    public const string RulesVersion = "avakhada-bphs-2";

    /// <summary>Reason code for an attribute this module has no cited table for.</summary>
    public const string NoCitedSource = "no-cited-source";

    /// <summary>The attributes reported as unavailable, in presentation order.</summary>
    public static readonly IReadOnlyList<string> WithheldAttributes = ["paya", "yunja", "namakshar"];

    private const double NakshatraSpan = 360.0 / 27.0;
    private const double PadaSpan = NakshatraSpan / 4.0;

    /// <summary>The 27 nakshatras from Ashwini.</summary>
    public static readonly IReadOnlyList<string> Nakshatras =
    [
        "Ashwini", "Bharani", "Krittika", "Rohini", "Mrigashira", "Ardra", "Punarvasu", "Pushya", "Ashlesha",
        "Magha", "Purva Phalguni", "Uttara Phalguni", "Hasta", "Chitra", "Swati", "Vishakha", "Anuradha", "Jyeshtha",
        "Mula", "Purva Ashadha", "Uttara Ashadha", "Shravana", "Dhanishta", "Shatabhisha", "Purva Bhadrapada",
        "Uttara Bhadrapada", "Revati"
    ];

    private static readonly string[] VimshottariLords =
        ["Ketu", "Venus", "Sun", "Moon", "Mars", "Rahu", "Jupiter", "Saturn", "Mercury"];

    private static readonly string[] Tatvas = ["Fire", "Earth", "Air", "Water"];


    /// <summary>One nakshatra position: name, 1-based pada and Vimshottari lord.</summary>
    public sealed record NakshatraPosition(int Number, string Name, int Pada, string Lord);

    /// <summary>The computed Avakhada attributes.</summary>
    /// <param name="LagnaSign">Zero-based ascendant sign, null when the ascendant is withheld.</param>
    public sealed record Result(
        string Varna,
        string Vashya,
        string Yoni,
        string Gana,
        string Nadi,
        string Tatva,
        int MoonSign,
        string MoonSignLord,
        NakshatraPosition Nakshatra,
        int? LagnaSign,
        string? LagnaLord,
        int SunSignSidereal,
        int SunSignTropical);

    /// <summary>Computes the table from the sidereal Moon, the Sun (both frames) and the ascendant when published.</summary>
    public static Result Compute(double moonSidereal, double sunSidereal, double sunTropical, double? ascendantSidereal)
    {
        var moonSign = KundaliEngine.SignOf(moonSidereal);
        var nakshatra = NakshatraOf(moonSidereal);
        int? lagna = ascendantSidereal is { } asc ? KundaliEngine.SignOf(asc) : null;
        var index = nakshatra.Number - 1;

        return new Result(
            VarnaOf(moonSign),
            VashyaOf(moonSidereal),
            Ashtakoota.NakshatraYoni[index],
            Ashtakoota.NakshatraGana[index],
            Ashtakoota.NakshatraNadi[index],
            TatvaOf(moonSign),
            moonSign,
            PlanetaryDignity.SignRuler(moonSign),
            nakshatra,
            lagna,
            lagna is { } sign ? PlanetaryDignity.SignRuler(sign) : null,
            KundaliEngine.SignOf(sunSidereal),
            KundaliEngine.SignOf(sunTropical));
    }

    /// <summary>The nakshatra, pada and lord of a sidereal longitude.</summary>
    public static NakshatraPosition NakshatraOf(double siderealLongitude)
    {
        var longitude = KundaliEngine.Normalize(siderealLongitude);
        var index = (int)Math.Floor(longitude / NakshatraSpan) % 27;
        var pada = ((int)Math.Floor((longitude - (index * NakshatraSpan)) / PadaSpan) % 4) + 1;
        return new NakshatraPosition(index + 1, Nakshatras[index], pada, VimshottariLords[index % 9]);
    }

    /// <summary>Element by sign: Aries fire, Taurus earth, Gemini air, Cancer water, and so on (BPHS 4).</summary>
    public static string TatvaOf(int sign) => Tatvas[((sign % 12) + 12) % 12 % 4];

    /// <summary>Varna by sign; see <see cref="RashiClasses.VarnaOf"/>.</summary>
    public static string VarnaOf(int sign) => RashiClasses.VarnaOf(sign);

    /// <summary>Vashya class; see <see cref="RashiClasses.VashyaOf(double)"/>.</summary>
    public static string VashyaOf(double siderealLongitude) => RashiClasses.VashyaOf(siderealLongitude);
}
