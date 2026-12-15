using System.Text.Json;
using MyVedicStar.API.Contracts;
using Xunit;

namespace MyVedicStar.Kundali.Tests.Unit;

/// <summary>
/// api#308. The guard that was missing: assert the <b>serialised</b> API payload against the UI's own zod schema.
/// </summary>
/// <remarks>
/// <para>
/// Existing tests compared API DTOs to hand-written fixtures, so both sides could drift and stay green. The UI
/// transport rejects the payload before rendering when <c>safeParse</c> fails - that is what made yogas and ashtakavarga
/// "fail to load" in production on a 200 response.
/// </para>
/// <para>
/// This test serialises the real response records through the same camelCase policy the API uses, then runs that JSON
/// through the actual <c>kundali-yogas.ts</c> / <c>kundali-ashtakavarga.ts</c> schema via node. A field the API stops
/// sending, renames, or shapes differently fails here - the property the fixture-based tests never had.
/// </para>
/// </remarks>
public sealed class UiContractConformanceTests
{
    private static readonly JsonSerializerOptions ApiJson = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
    };

    internal static void AssertUiSchemaAccepts(string schemaModule, string schemaExport, string json, string label)
    {
        var uiRepo = Environment.GetEnvironmentVariable("MYVEDICSTAR_UI_REPO") ?? "/mnt/disk/repos/myvedicstar-ui";
        var schemaPath = $"{uiRepo}/packages/contracts/src/{schemaModule}";
        if (!File.Exists(schemaPath))
        {
            Assert.Fail($"UI contract schema not found at {schemaPath}; set MYVEDICSTAR_UI_REPO to the UI checkout.");
        }

        var script = """
            import { registerHooks } from 'node:module';
            registerHooks({ resolve(specifier, context, nextResolve) {
                if (specifier.startsWith('.') && !/\.(ts|js|json)$/.test(specifier)) {
                    return nextResolve(specifier + '.ts', context);
                }
                return nextResolve(specifier, context);
            }});
            const mod = await import(process.argv[1]);
            const schema = mod[process.argv[2]];
            const payload = JSON.parse(process.argv[3]);
            const result = schema.safeParse(payload);
            console.log(JSON.stringify({ success: result.success, issues: result.success ? null : result.error.issues }));
            """;

        var psi = new System.Diagnostics.ProcessStartInfo("node")
        {
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
        };
        psi.ArgumentList.Add("--experimental-strip-types");
        psi.ArgumentList.Add("--input-type=module");
        psi.ArgumentList.Add("-e");
        psi.ArgumentList.Add(script);
        psi.ArgumentList.Add("--");
        psi.ArgumentList.Add(schemaPath);
        psi.ArgumentList.Add(schemaExport);
        psi.ArgumentList.Add(json);

        using var process = System.Diagnostics.Process.Start(psi)
            ?? throw new InvalidOperationException("could not start node");
        var stdout = process.StandardOutput.ReadToEnd();
        var stderr = process.StandardError.ReadToEnd();
        process.WaitForExit();

        Assert.True(process.ExitCode == 0, $"node failed for {label}: {stderr}");

        using var doc = JsonDocument.Parse(stdout);
        var success = doc.RootElement.GetProperty("success").GetBoolean();
        var issues = doc.RootElement.GetProperty("issues").ToString();
        Assert.True(success, $"{label}: UI zod schema rejected the serialised API payload.\n{issues}\npayload:\n{json}");
    }

    [Fact]
    public void Yogas_response_serialises_to_what_the_UI_schema_accepts()
    {
        // Covers every status the engine can emit. The #309 guard had only a satisfied assessment and an
        // indeterminate that already carried conditions, so it missed the indeterminate-with-no-conditions case
        // that every production response contains via `manglik` (api#312).
        var response = new KundaliYogasResponse(
            "computed",
            null,
            [
                new KundaliYogaAssessmentResponse("gaja-kesari", "gaja-kesari", "gaja-kesari", "Gaja Kesari Yoga",
                    "natal", "satisfied",
                    [new KundaliYogaConditionResponse("jupiter-kendra-moon", "Jupiter in a kendra from the Moon", "true")],
                    [new KundaliYogaFactorResponse("jupiter", "Jupiter in the 10th")], [], [], [], "yogas-classical-1"),
                new KundaliYogaAssessmentResponse("kemadruma", "raja", "kemadruma", "Kemadruma Yoga",
                    "natal", "not-satisfied",
                    [new KundaliYogaConditionResponse("moon-adjacent-graha", "A graha sits next to the Moon", "false")],
                    [], [], [], [], "yogas-classical-1"),
                new KundaliYogaAssessmentResponse("manglik", "manglik", "manglik", "Manglik Dosha",
                    "natal", "indeterminate",
                    [new KundaliYogaConditionResponse("Ascendant (house frame)", "Ascendant (house frame)", "unknown")],
                    [], [], [], [], "yogas-classical-1"),
            ],
            [new KundaliYogaFamilyResponse("gaja-kesari", true, null),
             new KundaliYogaFamilyResponse("raja", false, "rule-not-implemented")],
            ["yogas-classical-1"]);

        var json = JsonSerializer.Serialize(response, ApiJson);

        using var doc = JsonDocument.Parse(json);
        Assert.True(doc.RootElement.TryGetProperty("availability", out _), "yogas payload must carry availability");
        Assert.True(doc.RootElement.TryGetProperty("assessments", out _), "yogas payload must carry assessments[]");

        AssertUiSchemaAccepts("kundali-yogas.ts", "kundaliYogasSchema", json, "yogas");
    }

    [Fact]
    public void An_indeterminate_assessment_is_never_serialised_without_an_unknown_condition()
    {
        // The exact production failure: `manglik` is indeterminate with no conditions, and the schema rejects the
        // whole section ("indeterminate assessment ... requires at least one unknown condition"). The API must emit
        // the engine's UntestedComponents as unknown conditions - not nothing, and not filler.
        var shared = new MyVedicStar.Kundali.Shared.KundaliYogaAssessment(
            "manglik", "Manglik Dosha", "natal", "indeterminate",
            [], [], [], [], [],
            Complete: false,
            Reason: "unvalidated-reference",
            UntestedComponents: ["Ascendant (house frame)"]);

        var response = KawholeYogas(shared);

        // The schema must be the thing that fails, not this test's own assertion: the point is that the UI rejects
        // the payload, and the failure message must name it. So assertUiSchemaAccepts runs first.
        var json = JsonSerializer.Serialize(response, ApiJson);
        AssertUiSchemaAccepts("kundali-yogas.ts", "kundaliYogasSchema", json, "yogas-indeterminate");

        foreach (var assessment in response.Assessments.Where(a => a.Status == "indeterminate"))
        {
            Assert.Contains(assessment.Conditions, c => c.Truth == "unknown");
        }

        using var doc = JsonDocument.Parse(json);
        var conditions = doc.RootElement.GetProperty("assessments")[0].GetProperty("conditions");
        Assert.Equal("unknown", conditions[0].GetProperty("truth").GetString());
        Assert.Equal("Ascendant (house frame)", conditions[0].GetProperty("text").GetString());
    }

    /// <summary>Wraps a shared assessment into the response record the controller would return.</summary>
    private static KundaliYogasResponse KawholeYogas(
        MyVedicStar.Kundali.Shared.KundaliYogaAssessment assessment)
    {
        var section = new MyVedicStar.Kundali.Shared.KundaliYogasSection(
            "yogas-classical-1",
            [assessment],
            [],
            []);
        return KundaliYogasResponse.From(section);
    }

    [Fact]
    public void Ashtakavarga_response_serialises_to_what_the_UI_schema_accepts()
    {
        int[] bindus = [1,2,3,4,5,6,7,8,9,10,11,12];

        // Built through the shared section + From, with the planet key in the ENGINE's casing ("Sun"). The earlier
        // version of this fixture hand-wrote the schema's own lowercase "sun" and constructed the response record
        // directly - skipping the mapping that normalises - so it passed by construction and hid the value-level
        // defect (api#312). Keep it going through From, and keep the key as the engine spells it.
        var section = new MyVedicStar.Kundali.Shared.KundaliAshtakavargaSection(
            "ashtakavarga-1",
            new Dictionary<string, IReadOnlyList<int>>(StringComparer.Ordinal) { ["Sun"] = bindus },
            bindus,
            new MyVedicStar.Kundali.Shared.KundaliAshtakavargaTotals(
                new Dictionary<string, int>(StringComparer.Ordinal) { ["Sun"] = bindus.Sum() }, bindus.Sum()),
            []);

        var json = JsonSerializer.Serialize(KundaliAshtakavargaResponse.From(section), ApiJson);
        AssertUiSchemaAccepts("kundali-ashtakavarga.ts", "kundaliAshtakavargaSchema", json, "ashtakavarga");
    }

    // ---- api#312: real engine results, not hand-built fixtures ----
    //
    // The #309 guard was shaped right and valued wrong: its fixtures matched the schema by construction and never
    // exercised what the engine actually produces. These tests call the engine and serialise the real response, so a
    // casing or status mismatch fails here the way it failed in production.

    private static MyVedicStar.Kundali.Shared.KundaliYogasSection RealYogasSection()
    {
        var signs = new Dictionary<string, int>(StringComparer.Ordinal)
        {
            ["Sun"] = 0, ["Moon"] = 1, ["Mars"] = 2, ["Mercury"] = 3,
            ["Jupiter"] = 4, ["Venus"] = 5, ["Saturn"] = 6, ["Rahu"] = 7, ["Ketu"] = 8,
        };
        var result = MyVedicStar.Kundali.Calculation.Yogas.Evaluate(signs);
        return new MyVedicStar.Kundali.Shared.KundaliYogasSection(
            result.RulesVersion,
            result.Assessments.Select(ToShared).ToArray(),
            result.Indeterminate.Select(ToShared).ToArray(),
            []);
    }

    private static MyVedicStar.Kundali.Shared.KundaliYogaAssessment ToShared(
        MyVedicStar.Kundali.Calculation.Yogas.Assessment a) =>
        new(a.Code, a.Name, a.Scope, a.Status,
            a.Conditions.Select(c => new MyVedicStar.Kundali.Shared.KundaliYogaCondition(c.Text, c.Truth)).ToArray(),
            a.Supporting, a.Opposing, a.Exceptions, a.Cancellations, a.Complete, a.Reason, a.UntestedComponents);

    private static MyVedicStar.Kundali.Shared.KundaliAshtakavargaSection RealAshtakavargaSection()
    {
        var references = new Dictionary<string, int>(StringComparer.Ordinal)
        {
            ["Sun"] = 0, ["Moon"] = 1, ["Mars"] = 2, ["Mercury"] = 3,
            ["Jupiter"] = 4, ["Venus"] = 5, ["Saturn"] = 6, ["Ascendant"] = 7,
        };
        var scored = MyVedicStar.Kundali.Calculation.Ashtakavarga.ScoredPlanets;
        var bhinna = scored.ToDictionary(
            planet => planet,
            planet => (IReadOnlyList<int>)MyVedicStar.Kundali.Calculation.Ashtakavarga.Bhinna(planet, references),
            StringComparer.Ordinal);
        var sarva = MyVedicStar.Kundali.Calculation.Ashtakavarga.Sarva(
            bhinna.ToDictionary(p => p.Key, p => p.Value.ToArray(), StringComparer.Ordinal));
        var perPlanet = bhinna.ToDictionary(p => p.Key, p => p.Value.Sum(), StringComparer.Ordinal);
        return new MyVedicStar.Kundali.Shared.KundaliAshtakavargaSection(
            MyVedicStar.Kundali.Calculation.Ashtakavarga.RulesVersion,
            bhinna, sarva,
            new MyVedicStar.Kundali.Shared.KundaliAshtakavargaTotals(perPlanet, sarva.Sum()),
            []);
    }

    [Fact]
    public void Real_engine_yogas_section_parses_against_the_UI_schema()
    {
        var json = JsonSerializer.Serialize(KundaliYogasResponse.From(RealYogasSection()), ApiJson);
        AssertUiSchemaAccepts("kundali-yogas.ts", "kundaliYogasSchema", json, "yogas-real-engine");
    }

    [Fact]
    public void Real_engine_ashtakavarga_section_parses_against_the_UI_schema()
    {
        // The #312 defect: the engine names planets "Sun", the schema enum is lowercase, and totals.perPlanet is a
        // partialRecord over that same enum - so both the row key and the totals key must be normalised.
        var json = JsonSerializer.Serialize(KundaliAshtakavargaResponse.From(RealAshtakavargaSection()), ApiJson);
        AssertUiSchemaAccepts("kundali-ashtakavarga.ts", "kundaliAshtakavargaSchema", json, "ashtakavarga-real-engine");

        using var doc = JsonDocument.Parse(json);
        var planets = doc.RootElement.GetProperty("bhinna").EnumerateArray()
            .Select(row => row.GetProperty("planet").GetString()).ToArray();
        Assert.Equal(7, planets.Length);
        Assert.All(planets, p => Assert.Equal(p!.ToLowerInvariant(), p));
    }

    [Fact]
    public void Every_status_the_engine_emits_is_preserved_in_the_serialised_yogas_section()
    {
        // manglik is always indeterminate; the scored rules produce satisfied/not-satisfied. Assert the mapping does
        // not flatten the distinction the schema relies on.
        var response = KundaliYogasResponse.From(RealYogasSection());
        var statuses = response.Assessments.Select(a => a.Status).Distinct().ToArray();

        Assert.Contains("indeterminate", statuses);
        Assert.Contains(statuses, s => s is "satisfied" or "not-satisfied");

        var manglik = response.Assessments.Single(a => a.Code == "manglik");
        Assert.Equal("indeterminate", manglik.Status);
        Assert.Contains(manglik.Conditions, c => c.Truth == "unknown" && c.Text.Length > 0);
    }
}
