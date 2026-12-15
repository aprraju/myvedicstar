using System.Text.Json;
using MyVedicStar.API.Contracts;
using Xunit;

namespace MyVedicStar.Kundali.Tests.Unit;

/// <summary>
/// api#322: API-side payload guards for Kundali sections the UI parses with a zod schema.
/// </summary>
/// <remarks>
/// <para>
/// #311 and #316 were the same defect twice: an API payload the UI schema rejected, found only after deploy. The
/// conformance helper existed but almost nothing called it. Each test here builds the section from the PRODUCTION
/// code path (KundaliCapabilities.Report / the engine) and runs the serialised response through the real UI schema -
/// never a hand-built fixture, which is what let #309 pass by construction.
/// </para>
/// <para>
/// Sections whose real record needs a full chart (overview, dashas, planets, charts, bala, transits, remedies,
/// interpretations) are tracked on #322 and need an engine fixture first.
/// </para>
/// </remarks>
public sealed class UiSchemaCoverageTests
{
    private static readonly JsonSerializerOptions ApiJson = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
    };

    /// <summary>
    /// Capabilities is served by a static report with no chart dependency, so it can be guarded today.
    /// </summary>
    [Fact]
    public void Capabilities_response_serialises_to_what_the_UI_schema_accepts()
    {
        var report = MyVedicStar.Kundali.Shared.KundaliCapabilities.Report();
        var json = JsonSerializer.Serialize(KundaliCapabilitiesResponse.From(report), ApiJson);

        UiContractConformanceTests.AssertUiSchemaAccepts(
            "kundali-capabilities.ts", "kundaliCapabilitiesSchema", json, "capabilities");
    }
}
