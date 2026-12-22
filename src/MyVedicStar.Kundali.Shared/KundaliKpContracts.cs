namespace MyVedicStar.Kundali.Shared;

/// <summary>The 27 nakshatras from Ashwini, each 13°20′ of sidereal longitude.</summary>
public static class KundaliNakshatras
{
    private static readonly string[] Names =
    [
        "Ashwini", "Bharani", "Krittika", "Rohini", "Mrigashira", "Ardra", "Punarvasu", "Pushya", "Ashlesha",
        "Magha", "Purva Phalguni", "Uttara Phalguni", "Hasta", "Chitra", "Swati", "Vishakha", "Anuradha",
        "Jyeshtha", "Mula", "Purva Ashadha", "Uttara Ashadha", "Shravana", "Dhanishta", "Shatabhisha",
        "Purva Bhadrapada", "Uttara Bhadrapada", "Revati",
    ];

    public static IReadOnlyList<string> All { get; } = Names;

    private const double Span = 360.0 / 27.0;

    /// <summary>The nakshatra and its pada (1..4) of a sidereal longitude.</summary>
    public static (string Nakshatra, int Pada) Of(double siderealLongitude)
    {
        var wrapped = ((siderealLongitude % 360.0) + 360.0) % 360.0;
        var index = Math.Min((int)Math.Floor(wrapped / Span), 26);
        var pada = Math.Min((int)Math.Floor((wrapped - (index * Span)) / (Span / 4.0)), 3) + 1;
        return (Names[index], pada);
    }
}

/// <summary>The four KP lords of a point: sign, star (nakshatra), sub and sub-sub.</summary>
public sealed record KundaliKpLords(string SignLord, string StarLord, string SubLord, string SubSubLord);

/// <summary>One planet in the KP chart. <c>Longitude</c> is sidereal under the KP ayanamsa, 0..360; <c>House</c> is the
/// Placidus bhava (1..12) the planet occupies.</summary>
public sealed record KundaliKpPlanet(string Planet, double Longitude, string Sign, string Nakshatra, int Pada,
    bool? Retrograde, int House, KundaliKpLords Lords);

/// <summary>One Placidus cusp under the KP ayanamsa.</summary>
public sealed record KundaliKpCusp(int House, double Longitude, string Sign, string Nakshatra, int Pada,
    KundaliKpLords Lords);

/// <summary>The four KP significator levels of one house, strongest first.</summary>
public sealed record KundaliKpHouseSignificators(int House, IReadOnlyList<string> OccupantsStar,
    IReadOnlyList<string> Occupants, IReadOnlyList<string> OwnersStar, IReadOnlyList<string> Owners);

/// <summary>The houses one planet signifies, by the four KP levels.</summary>
public sealed record KundaliKpPlanetSignificators(string Planet, string StarLord, IReadOnlyList<int> StarLordOccupies,
    IReadOnlyList<int> Occupies, IReadOnlyList<int> StarLordOwns, IReadOnlyList<int> Owns);

/// <summary>
/// The KP (Krishnamurti Paddhati) section. Empty lists with an entry in <see cref="Unsupported"/> when the chart cannot
/// be cast: an inexact birth time, or an ascendant the engine does not publish (Placidus needs the same gate).
/// </summary>
public sealed record KundaliKpSection(
    string Ayanamsa,
    double? AyanamsaDegrees,
    string HouseSystem,
    string NodeConvention,
    IReadOnlyList<KundaliKpPlanet> Planets,
    IReadOnlyList<KundaliKpCusp> Cusps,
    IReadOnlyList<KundaliKpHouseSignificators> HouseSignificators,
    IReadOnlyList<KundaliKpPlanetSignificators> PlanetSignificators,
    IReadOnlyList<KundaliUnsupportedField> Unsupported);

/// <summary>
/// KP ruling planets at one instant and place: the lords of the rising degree and of the Moon, and the day lord.
/// <c>RulingPlanets</c> lists them once each, in the conventional order (ascendant sign, star and sub lords; Moon sign,
/// star and sub lords; day lord).
/// </summary>
public sealed record KundaliKpRulingPlanets(
    DateTimeOffset At,
    string TimezoneId,
    double? AscendantLongitude,
    KundaliKpLords? Ascendant,
    double MoonLongitude,
    KundaliKpLords Moon,
    string? DayLord,
    IReadOnlyList<string> RulingPlanets,
    IReadOnlyList<KundaliUnsupportedField> Unsupported);

/// <summary>The conventions every KP section states, so a reader never has to assume them.</summary>
public static class KundaliKpConventions
{
    /// <summary>Krishnamurti's ayanamsa as Swiss Ephemeris defines it (SE_SIDM_KRISHNAMURTI).</summary>
    public const string Ayanamsa = "Krishnamurti";

    public const string HouseSystem = "Placidus";

    /// <summary>The engine's node convention, carried into KP unchanged.</summary>
    public const string NodeConvention = "MeanNode";
}
