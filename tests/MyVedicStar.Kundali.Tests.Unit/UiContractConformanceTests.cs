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

    private static void AssertUiSchemaAccepts(string schemaModule, string schemaExport, string json, string label)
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
        var response = new KundaliYogasResponse(
            "computed",
            null,
            [new KundaliYogaAssessmentResponse("gaja-kesari", "gaja-kesari", "gaja-kesari", "Gaja Kesari Yoga",
                "natal", "satisfied",
                [new KundaliYogaConditionResponse("jupiter-kendra-moon", "Jupiter in a kendra from the Moon", "true")],
                [new KundaliYogaFactorResponse("jupiter", "Jupiter in the 10th")], [], [], [],
                "yogas-classical-1")],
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
    public void Ashtakavarga_response_serialises_to_what_the_UI_schema_accepts()
    {
        int[] bindus = [1,2,3,4,5,6,7,8,9,10,11,12];
        var response = new KundaliAshtakavargaResponse(
            "computed",
            null,
            "ashtakavarga-1",
            [new KundaliAshtakavargaBhinnaRow("sun", bindus, bindus.Sum())],
            bindus,
            new KundaliAshtakavargaTotalsResponse(new Dictionary<string, int> { ["sun"] = bindus.Sum() }, bindus.Sum()),
            new KundaliAshtakavargaLegendResponse("ashtakavarga-1", "Sarvashtakavarga", null));

        var json = JsonSerializer.Serialize(response, ApiJson);
        AssertUiSchemaAccepts("kundali-ashtakavarga.ts", "kundaliAshtakavargaSchema", json, "ashtakavarga");
    }
}
