using System.Text.Json.Serialization;
using MyVedicStar.Kundali.Shared;

namespace MyVedicStar.API.Contracts;

/// <summary>A sign chart in the charts section's shape (twelve houses from Aries, placements with their degree in the
/// sign), so the UI draws it with the same renderer. <c>ascendantSign</c> is the sign treated as the first house.</summary>
public sealed record KundaliSignChartResponse(
    IReadOnlyList<KundaliChartHouseResponse> Houses,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? AscendantSign)
{
    internal static KundaliSignChartResponse? From(KundaliSignChart? chart) => chart is null
        ? null
        : new(chart.Houses.Select(KundaliChartHouseResponse.From).ToArray(), chart.AscendantSign);
}

/// <summary>Jaimini section (UI <c>kundaliJaiminiSchema</c>). Karaka and lord ids are lower case; chart placements
/// keep the charts section's display names (<c>Sun</c>, <c>A1</c>).</summary>
public sealed record KundaliJaiminiResponse(
    string Availability,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Reason,
    string KarakaScheme,
    string PadaRules,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] IReadOnlyList<KundaliJaiminiKarakaResponse>? Karakas,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? KarakamsaSign,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] KundaliSignChartResponse? KarakamsaChart,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] KundaliSignChartResponse? SwamsaChart,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] IReadOnlyList<KundaliArudhaPadaResponse>? ArudhaPadas,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] KundaliSignChartResponse? ArudhaChart)
{
    public static KundaliJaiminiResponse From(KundaliJaiminiSection value)
    {
        ArgumentNullException.ThrowIfNull(value);
        if (value.Unsupported.Count > 0 || value.Karakas.Count == 0)
            return new KundaliJaiminiResponse("unsupported",
                AvailabilityReason.From(value.Unsupported.FirstOrDefault()?.Reason), value.KarakaScheme,
                value.PadaRules, null, null, null, null, null, null);

        return new KundaliJaiminiResponse("computed", null, value.KarakaScheme, value.PadaRules,
            value.Karakas.Select(karaka => new KundaliJaiminiKarakaResponse(karaka.Karaka.ToLowerInvariant(),
                karaka.Planet.ToLowerInvariant(), karaka.DegreesInSign)).ToArray(),
            value.KarakamsaSign,
            KundaliSignChartResponse.From(value.KarakamsaChart),
            KundaliSignChartResponse.From(value.SwamsaChart),
            value.ArudhaPadas.Select(pada => new KundaliArudhaPadaResponse(pada.Pada, pada.House, pada.Sign,
                pada.Lord.ToLowerInvariant(), pada.Exception)).ToArray(),
            KundaliSignChartResponse.From(value.ArudhaChart));
    }
}

public sealed record KundaliJaiminiKarakaResponse(string Karaka, string Planet, double DegreesInSign);

/// <summary>One Arudha pada; <c>A12</c> is the Upapada. <c>exception</c> is true when a BPHS exception moved it.</summary>
public sealed record KundaliArudhaPadaResponse(string Pada, int House, string Sign, string Lord, bool Exception);

/// <summary>Upagrahas section (UI <c>kundaliUpagrahasSchema</c>). Names are lower case ids (<c>dhuma</c>,
/// <c>gulika</c>); <c>timeBasedReason</c> explains a missing Gulika/Mandi.</summary>
public sealed record KundaliUpagrahasResponse(
    string Availability,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Reason,
    string Rules,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] IReadOnlyList<KundaliUpagrahaResponse>? Upagrahas,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? TimeBasedReason,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] KundaliSignChartResponse? Chart)
{
    public static KundaliUpagrahasResponse From(KundaliUpagrahasSection value)
    {
        ArgumentNullException.ThrowIfNull(value);
        if (value.Unsupported.Count > 0 || value.Upagrahas.Count == 0)
            return new KundaliUpagrahasResponse("unsupported",
                AvailabilityReason.From(value.Unsupported.FirstOrDefault()?.Reason), value.Rules, null, null, null);

        return new KundaliUpagrahasResponse("computed", null, value.Rules,
            value.Upagrahas.Select(point => new KundaliUpagrahaResponse(point.Name.ToLowerInvariant(), point.Basis,
                point.Longitude, point.Sign, point.DegreeWithinSign, point.Nakshatra, point.Pada)).ToArray(),
            value.TimeBasedReason,
            KundaliSignChartResponse.From(value.Chart));
    }
}

public sealed record KundaliUpagrahaResponse(string Name, string Basis, double Longitude, string Sign,
    [property: JsonPropertyName("degree")] decimal DegreeWithinSign, string Nakshatra, int Pada);
