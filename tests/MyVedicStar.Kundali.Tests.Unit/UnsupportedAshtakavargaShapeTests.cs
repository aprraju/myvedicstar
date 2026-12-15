using System.Text.Json;
using MyVedicStar.API.Contracts;
using Xunit;

namespace MyVedicStar.Kundali.Tests.Unit;

/// <summary>
/// api#316: an unsupported Ashtakavarga response must serialise to a payload the UI schema accepts.
/// </summary>
/// <remarks>
/// <para>
/// #311 changed the availability flag but left the DATA fields populated on an unsupported response: bhinna:[] and
/// sarva:[] and totals and legend. The UI schema declares sarva as z.array(bindu).length(12), so a PRESENT-BUT-EMPTY
/// sarva fails with too_small - the transport rejects the payload and the section errors again.
/// </para>
/// <para>
/// The missing guard was that the #311 tests asserted the flag and never ran the payload through the schema. Both
/// tests here go through the real UI schema via the same node helper the other conformance tests use.
/// </para>
/// </remarks>
public sealed class UnsupportedAshtakavargaShapeTests
{
    private static readonly JsonSerializerOptions ApiJson = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
    };

    private static MyVedicStar.Kundali.Shared.KundaliAshtakavargaSection UnsupportedSection() =>
        new("ashtakavarga-0",
            new Dictionary<string, IReadOnlyList<int>>(),
            [],
            new MyVedicStar.Kundali.Shared.KundaliAshtakavargaTotals(new Dictionary<string, int>(), 0),
            [
                new MyVedicStar.Kundali.Shared.KundaliUnsupportedField(
                    "Bhinna", MyVedicStar.Kundali.Shared.KundaliUnsupportedReasons.UnvalidatedReference),
                new MyVedicStar.Kundali.Shared.KundaliUnsupportedField(
                    "Sarva", MyVedicStar.Kundali.Shared.KundaliUnsupportedReasons.UnvalidatedReference),
            ]);

    [Fact]
    public void An_unsupported_ashtakavarga_response_is_accepted_by_the_UI_schema()
    {
        var json = JsonSerializer.Serialize(KundaliAshtakavargaResponse.From(UnsupportedSection()), ApiJson);

        // Was RED before the fix: the payload carried sarva:[], which fails too_small (expected exactly 12 items).
        UiContractConformanceTests.AssertUiSchemaAccepts(
            "kundali-ashtakavarga.ts", "kundaliAshtakavargaSchema", json, "ashtakavarga-unsupported");
    }

    /// <summary>
    /// The counter-test: a genuinely computed section must still carry the FULL payload and parse.
    /// </summary>
    /// <remarks>
    /// Without this, "omit every field" would satisfy the unsupported test - the vacuity trap that made the #311
    /// guard pass while the payload was invalid. It also pins that the WhenWritingNull change did not start dropping
    /// a field a computed payload needs.
    /// </remarks>
    [Fact]
    public void A_computed_ashtakavarga_response_still_carries_the_full_payload_and_parses()
    {
        int[] bindus = [1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12];
        var section = new MyVedicStar.Kundali.Shared.KundaliAshtakavargaSection(
            "ashtakavarga-1",
            new Dictionary<string, IReadOnlyList<int>>(StringComparer.Ordinal) { ["Sun"] = bindus },
            bindus,
            new MyVedicStar.Kundali.Shared.KundaliAshtakavargaTotals(
                new Dictionary<string, int>(StringComparer.Ordinal) { ["Sun"] = bindus.Sum() }, bindus.Sum()),
            []);

        var json = JsonSerializer.Serialize(KundaliAshtakavargaResponse.From(section), ApiJson);

        // The five parts must be PRESENT on a computed section - the schema's superRefine requires the whole payload.
        using var doc = JsonDocument.Parse(json);
        Assert.Equal("computed", doc.RootElement.GetProperty("availability").GetString());
        Assert.True(doc.RootElement.TryGetProperty("bhinna", out _), "computed must carry bhinna");
        Assert.True(doc.RootElement.TryGetProperty("sarva", out _), "computed must carry sarva");
        Assert.True(doc.RootElement.TryGetProperty("totals", out _), "computed must carry totals");
        Assert.True(doc.RootElement.TryGetProperty("legend", out _), "computed must carry legend");
        Assert.True(doc.RootElement.TryGetProperty("rulesVersion", out _), "computed must carry rulesVersion");

        UiContractConformanceTests.AssertUiSchemaAccepts(
            "kundali-ashtakavarga.ts", "kundaliAshtakavargaSchema", json, "ashtakavarga-computed");
    }
}
