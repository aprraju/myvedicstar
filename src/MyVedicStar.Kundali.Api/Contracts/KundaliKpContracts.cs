using System.Text.Json.Serialization;
using MyVedicStar.Kundali.Shared;

namespace MyVedicStar.API.Contracts;

/// <summary>
/// The KP section as the UI's <c>kundali-kp.ts</c> schema reads it. Planet and lord names are lower case
/// (<c>sun</c>…<c>ketu</c>), as in the planets section. When <c>availability</c> is <c>unsupported</c> only the
/// conventions and the reason are sent - never empty tables that would read as "no planets".
/// </summary>
public sealed record KundaliKpResponse(
    string Availability,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Reason,
    string Ayanamsa,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] double? AyanamsaDegrees,
    string HouseSystem,
    string NodeConvention,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] IReadOnlyList<KundaliKpPointResponse>? Planets,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] IReadOnlyList<KundaliKpPointResponse>? Cusps,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] IReadOnlyList<KundaliKpHouseSignificatorsResponse>? HouseSignificators,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] IReadOnlyList<KundaliKpPlanetSignificatorsResponse>? PlanetSignificators)
{
    public static KundaliKpResponse From(KundaliKpSection value)
    {
        ArgumentNullException.ThrowIfNull(value);
        if (value.Unsupported.Count > 0 || value.Cusps.Count == 0)
        {
            return new KundaliKpResponse("unsupported",
                AvailabilityReason.From(value.Unsupported.FirstOrDefault()?.Reason), value.Ayanamsa, null,
                value.HouseSystem, value.NodeConvention, null, null, null, null);
        }

        return new KundaliKpResponse("computed", null, value.Ayanamsa, value.AyanamsaDegrees, value.HouseSystem,
            value.NodeConvention,
            value.Planets.Select(planet => KundaliKpPointResponse.From(Id(planet.Planet), planet.Longitude,
                planet.Sign, planet.Nakshatra, planet.Pada, planet.Lords, planet.Retrograde, planet.House)).ToArray(),
            value.Cusps.Select(cusp => KundaliKpPointResponse.From(null, cusp.Longitude, cusp.Sign, cusp.Nakshatra,
                cusp.Pada, cusp.Lords, null, cusp.House)).ToArray(),
            value.HouseSignificators.Select(house => new KundaliKpHouseSignificatorsResponse(house.House,
                [Ids(house.OccupantsStar), Ids(house.Occupants), Ids(house.OwnersStar), Ids(house.Owners)]))
                .ToArray(),
            value.PlanetSignificators.Select(planet => new KundaliKpPlanetSignificatorsResponse(Id(planet.Planet),
                Id(planet.StarLord), [planet.StarLordOccupies, planet.Occupies, planet.StarLordOwns, planet.Owns]))
                .ToArray());
    }

    internal static string Id(string planet) => planet.ToLowerInvariant();

    internal static IReadOnlyList<string> Ids(IReadOnlyList<string> planets) => planets.Select(Id).ToArray();
}

/// <summary>A planet or a cusp with its KP lords. <c>planet</c> is absent for a cusp; <c>house</c> is the cusp number,
/// or the bhava a planet occupies.</summary>
public sealed record KundaliKpPointResponse(
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Planet,
    double Longitude,
    string Sign,
    string Nakshatra,
    int Pada,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] bool? Retrograde,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] int? House,
    string SignLord,
    string StarLord,
    string SubLord,
    string SubSubLord)
{
    internal static KundaliKpPointResponse From(string? planet, double longitude, string sign, string nakshatra,
        int pada, KundaliKpLords lords, bool? retrograde, int? house) =>
        new(planet, Math.Round(longitude, 6), sign, nakshatra, pada, retrograde, house,
            KundaliKpResponse.Id(lords.SignLord), KundaliKpResponse.Id(lords.StarLord),
            KundaliKpResponse.Id(lords.SubLord), KundaliKpResponse.Id(lords.SubSubLord));
}

/// <summary>Four levels, strongest first: occupants' star, occupants, owner's star, owner.</summary>
public sealed record KundaliKpHouseSignificatorsResponse(int House, IReadOnlyList<IReadOnlyList<string>> Levels);

/// <summary>Four levels of houses: star lord's house, own house, houses the star lord owns, houses owned.</summary>
public sealed record KundaliKpPlanetSignificatorsResponse(string Planet, string StarLord,
    IReadOnlyList<IReadOnlyList<int>> Levels);

/// <summary>KP ruling planets at an instant and place (the UI's <c>kundaliKpRulingPlanetsSchema</c>).</summary>
public sealed record KundaliKpRulingPlanetsResponse(
    DateTimeOffset At,
    string TimezoneId,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] KundaliKpPointResponse? Ascendant,
    KundaliKpPointResponse Moon,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? DayLord,
    IReadOnlyList<string> RulingPlanets,
    IReadOnlyList<KundaliKpUnsupportedResponse> Unsupported)
{
    public static KundaliKpRulingPlanetsResponse From(KundaliKpRulingPlanets value)
    {
        ArgumentNullException.ThrowIfNull(value);
        return new KundaliKpRulingPlanetsResponse(value.At, value.TimezoneId,
            value.AscendantLongitude is { } lagna && value.Ascendant is { } lords ? Point(lagna, lords) : null,
            Point(value.MoonLongitude, value.Moon),
            value.DayLord is { } day ? KundaliKpResponse.Id(day) : null,
            KundaliKpResponse.Ids(value.RulingPlanets),
            value.Unsupported.Select(gap => new KundaliKpUnsupportedResponse(gap.Path, gap.Reason)).ToArray());
    }

    private static KundaliKpPointResponse Point(double longitude, KundaliKpLords lords)
    {
        var (nakshatra, pada) = KundaliNakshatras.Of(longitude);
        return KundaliKpPointResponse.From(null, longitude, KundaliSigns.NameOf((int)Math.Floor(longitude / 30.0) % 12),
            nakshatra, pada, lords, null, null);
    }
}

/// <summary>A withheld part of the ruling planets and why (e.g. <c>ascendant</c>, <c>unvalidated-reference</c>).</summary>
public sealed record KundaliKpUnsupportedResponse(string Path, string Reason);
