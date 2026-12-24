using System.Text.Json;
using System.Text.Json.Serialization;

namespace MyVedicStar.Kundali.Integration.RuleEngine;

// The Rule Engine's wire contract (its MyVedicStar.Astrology.Contracts assembly, evaluation contract 1.0), restated
// here with only the members Star sends or reads. The engine rejects unknown request members, so every request member
// below exists in that contract; responses are read leniently, so members the engine adds later are ignored.

internal static class RuleEngineWire
{
    public const string ContractVersion = "1.0";

    /// <summary>camelCase, string enums, nulls left out: an omitted optional member means "not supplied".</summary>
    public static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    };
}

internal sealed record WireEvaluationRequest(
    string ContractVersion,
    string Scope,
    string TraditionPolicyId,
    string Locale,
    WireFactsSnapshot Facts);

internal sealed record WireFactsSnapshot(
    string SnapshotId,
    string CalculationEngineVersion,
    string CalculationSettingsHash,
    string BirthTimePrecision,
    WireConventions Conventions,
    IReadOnlyList<WireChart> Charts,
    IReadOnlyList<object> DashaPeriods,
    IReadOnlyList<object> TransitFacts);

internal sealed record WireConventions(string Zodiac, string AyanamsaId, string HouseSystem, string NodeConvention,
    string AspectPolicy);

internal sealed record WireChart(string ChartId, IReadOnlyList<WirePlanet> PlanetFacts, WireFact<int>? AscendantSign,
    WireFact<double>? AscendantLongitude);

internal sealed record WirePlanet(
    string PlanetId,
    WireFact<int>? Sign,
    WireFact<double>? Longitude,
    WireFact<int>? House,
    WireFact<bool>? Retrograde,
    WireFact<bool>? Combust,
    WireFact<int>? Nakshatra,
    WireFact<int>? Pada);

/// <summary>A fact: <c>Known</c> with a value, or another availability with the reason code.</summary>
internal sealed record WireFact<T>(string Availability, T? Value, string? ReasonCode) where T : struct
{
    public static WireFact<T> Known(T value) => new("Known", value, null);

    public static WireFact<T> Missing(string reasonCode) => new("Missing", null, reasonCode);
}

internal sealed record WireEvaluationResponse(
    string KnowledgeBaseRelease,
    IReadOnlyList<WireFinding>? Findings,
    IReadOnlyList<WireEvidence>? Evidence,
    IReadOnlyList<WireRendered>? Rendered);

internal sealed record WireFinding(
    string RuleId,
    string VariantId,
    string? TraditionPolicyId,
    string State,
    IReadOnlyList<string>? EvidenceIds,
    IReadOnlyList<string>? ReasonCodes,
    IReadOnlyList<string>? UnavailableCapabilities);

internal sealed record WireEvidence(string EvidenceId, string Role, string? ClauseId, string Result);

internal sealed record WireRendered(string SectionKey, string Text);

internal sealed record WireCatalogPage(IReadOnlyList<WireCatalogItem>? Items, string? ReleaseId);

internal sealed record WireCatalogItem(string Type, string ItemId);

internal sealed record WirePublishedItem(string ReleaseId, JsonElement Content, IReadOnlyList<WireSource>? Sources);

internal sealed record WireSource(string SourceId, string Title, string? Locator);
