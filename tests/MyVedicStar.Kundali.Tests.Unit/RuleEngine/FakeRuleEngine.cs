using System.Net;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using MyVedicStar.Caching;
using MyVedicStar.Kundali.Integration.RuleEngine;
using NSubstitute;

namespace MyVedicStar.Kundali.Tests.Unit.RuleEngine;

/// <summary>
/// An in-process stand-in for the MyVedicStar Rule Engine's HTTP API: the catalog policy list, the per-policy natal
/// evaluation and the per-rule catalog entry, in the engine's own response shapes (extra members included, so the
/// client's lenient reading is exercised). The release and its content are synthetic.
/// </summary>
internal sealed class FakeRuleEngine : HttpMessageHandler
{
    public const string Release = "MVS-KB-TEST";
    public const string Lunar = "POLICY-VARAHAMIHIRA-BJ1885";
    public const string Mahapurusha = "POLICY-MAHAPURUSHA-BS1884";
    public const string Modern = "POLICY-MODERN-KAALSARP";

    /// <summary>Status to answer every call with instead of a normal response (for example 503).</summary>
    public HttpStatusCode? FailWith { get; set; }

    /// <summary>Delay before answering, to exercise the client's time budget.</summary>
    public TimeSpan Delay { get; set; } = TimeSpan.Zero;

    public int Calls { get; private set; }

    public List<JsonNode> EvaluationRequests { get; } = [];

    private static readonly (string RuleId, string Variant, string Policy, string Category, string State,
        string[] Reasons, string[] Unavailable, (string Clause, string Result)[] Clauses, string? Text, string Title,
        string? Locator)[] Rules =
    [
        ("YOGA_KEMADRUMA", "BJ1885", Lunar, "LunarYoga", "Present", [], [],
            [("second-from-moon-empty", "True"), ("twelfth-from-moon-empty", "True")],
            "Kemadruma yoga (Present): neither the second nor the twelfth sign from the Moon holds a planet.",
            "The Brihat jataka of Varaha Mihira", "chapter 13, verse 5-6"),
        ("YOGA_SUNAPHA", "BJ1885", Lunar, "LunarYoga", "Absent", [], [],
            [("second-from-moon-occupied", "False")], null, "The Brihat jataka of Varaha Mihira", "chapter 13, verse 3"),
        ("YOGA_HAMSA", "BS1884", Mahapurusha, "PanchaMahapurusha", "Indeterminate", ["BIRTH_TIME_UNKNOWN"],
            ["D1.PlanetHouse.Jupiter"], [("own-or-exaltation-sign", "True"), ("kendra-from-lagna", "Unknown")], null,
            "The Brihat samhita of Varaha Mihira", "chapter 69, verse 1"),
        ("DOSHA_KAAL_SARP", "MODERN", Modern, "ModernNodalCombination", "Present", [], [], [],
            "Kaal Sarp, Modern (not from classical texts) (Present): all seven planets lie on one side of the nodes.",
            "MyVedicStar Kaal Sarp specification", null),
        ("YOGA_NOT_YET_MAPPED", "BJ1885", Lunar, "LunarYoga", "Present", [], [], [], "Not mapped.",
            "The Brihat jataka of Varaha Mihira", null),
    ];

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        Calls++;
        if (Delay > TimeSpan.Zero)
            await Task.Delay(Delay, cancellationToken);
        if (FailWith is { } status)
            return Json(status, new JsonObject { ["title"] = "Catalog unavailable" });

        var path = request.RequestUri!.AbsolutePath;
        if (request.Method == HttpMethod.Get && path == "/api/v1/knowledge/catalog")
            return Json(HttpStatusCode.OK, PolicyPage());
        if (request.Method == HttpMethod.Post && path == "/api/v1/evaluations")
        {
            var body = JsonNode.Parse(await request.Content!.ReadAsStringAsync(cancellationToken))!;
            EvaluationRequests.Add(body);
            return Json(HttpStatusCode.OK, Evaluation(body["traditionPolicyId"]!.GetValue<string>()));
        }

        if (request.Method == HttpMethod.Get && path.StartsWith("/api/v1/knowledge/catalog/Rule/", StringComparison.Ordinal))
            return Json(HttpStatusCode.OK, RuleItem(Uri.UnescapeDataString(path["/api/v1/knowledge/catalog/Rule/".Length..])));
        return new HttpResponseMessage(HttpStatusCode.NotFound);
    }

    private static JsonObject PolicyPage() => new()
    {
        ["items"] = new JsonArray([.. new[] { Lunar, Mahapurusha, Modern }.Select(id => (JsonNode)new JsonObject
        {
            ["type"] = "Policy", ["itemId"] = id, ["variantId"] = null, ["version"] = "1.0.0", ["locale"] = null,
            ["contentSha256"] = "00",
        })]),
        ["nextCursor"] = null,
        ["releaseId"] = Release,
    };

    private static JsonObject Evaluation(string policy)
    {
        var findings = new JsonArray();
        var evidence = new JsonArray();
        var rendered = new JsonArray();
        foreach (var rule in Rules)
        {
            var own = rule.Policy == policy;
            var ids = new JsonArray();
            if (own)
            {
                var root = $"ev:{rule.RuleId}/{rule.Variant}:Formation:formation";
                ids.Add(root);
                evidence.Add(Evidence(root, "formation", rule.State == "Present" ? "True" : "False"));
                foreach (var (clause, result) in rule.Clauses)
                {
                    var id = $"ev:{rule.RuleId}/{rule.Variant}:Formation:{clause}";
                    ids.Add(id);
                    evidence.Add(Evidence(id, clause, result));
                    // A derived sub-clause, which the client must not show.
                    ids.Add(id + ".0");
                    evidence.Add(Evidence(id + ".0", clause + ".0", result));
                }

                if (rule.State == "Present" && rule.Text is { } text)
                {
                    rendered.Add(new JsonObject
                    {
                        ["sectionKey"] = $"finding:{rule.RuleId}/{rule.Variant}",
                        ["contentKey"] = "interpretation.x",
                        ["contentVersion"] = "1.0.0",
                        ["locale"] = "en",
                        ["text"] = text,
                        ["evidenceIds"] = new JsonArray(),
                    });
                }
            }

            findings.Add(new JsonObject
            {
                ["ruleId"] = rule.RuleId,
                ["variantId"] = rule.Variant,
                ["ruleVersion"] = "1.0.0",
                ["type"] = rule.RuleId.StartsWith("DOSHA", StringComparison.Ordinal) ? "Dosha" : "Yoga",
                ["traditionPolicyId"] = rule.Policy,
                ["state"] = own ? rule.State : "NotApplicable",
                ["formation"] = "Unknown",
                ["exclusion"] = null,
                ["cancellation"] = null,
                ["modifiers"] = new JsonArray(),
                ["evidenceIds"] = ids,
                ["reasonCodes"] = new JsonArray([.. (own ? rule.Reasons : ["OUT_OF_SCOPE"]).Select(r => (JsonNode)r)]),
                ["unavailableCapabilities"] = new JsonArray([.. (own ? rule.Unavailable : []).Select(c => (JsonNode)c)]),
                ["sourceIds"] = new JsonArray("SRC-TEST"),
            });
        }

        return new JsonObject
        {
            ["contractVersion"] = "1.0",
            ["evaluationId"] = "e1",
            ["inputFactsHash"] = "h",
            ["calculationEngineVersion"] = "v",
            ["knowledgeBaseRelease"] = Release,
            ["manifestSha256"] = "m",
            ["rulesRuntimeVersion"] = "0.1.0",
            ["scope"] = "Natal",
            ["status"] = "Partial",
            ["asOfUtc"] = null,
            ["validUntilUtc"] = null,
            ["locale"] = "en",
            ["localeFallback"] = false,
            ["renderMode"] = "Template",
            ["findings"] = findings,
            ["predictions"] = new JsonArray(),
            ["remedies"] = new JsonArray(),
            ["evidence"] = evidence,
            ["limitations"] = new JsonArray(),
            ["rendered"] = rendered,
            ["disclaimer"] = "For information only.",
        };
    }

    private static JsonObject Evidence(string id, string clause, string result) => new()
    {
        ["evidenceId"] = id,
        ["definitionId"] = "x",
        ["variantId"] = null,
        ["definitionVersion"] = "1.0.0",
        ["role"] = "Formation",
        ["clauseId"] = clause,
        ["operator"] = "all",
        ["result"] = result,
        ["observations"] = new JsonArray(),
        ["sourceIds"] = new JsonArray(),
        ["reasonCodes"] = new JsonArray(),
    };

    private static JsonObject RuleItem(string ruleId)
    {
        var rule = Rules.Single(r => r.RuleId == ruleId);
        return new JsonObject
        {
            ["key"] = new JsonObject { ["type"] = "Rule", ["itemId"] = rule.RuleId, ["variantId"] = rule.Variant },
            ["releaseId"] = Release,
            ["contentSha256"] = "00",
            ["content"] = new JsonObject { ["ruleId"] = rule.RuleId, ["category"] = rule.Category },
            ["sources"] = new JsonArray(new JsonObject
            {
                ["sourceId"] = "SRC-TEST",
                ["title"] = rule.Title,
                ["locator"] = rule.Locator,
            }),
            ["localeFallback"] = false,
        };
    }

    private static HttpResponseMessage Json(HttpStatusCode status, JsonNode body) => new(status)
    {
        Content = new StringContent(body.ToJsonString(), Encoding.UTF8, "application/json"),
    };

    /// <summary>The real client over this fake, with a no-op cache and a short time budget.</summary>
    public RuleEngineClient Client(RuleEngineOptions? options = null, RuleEngineCircuit? circuit = null)
    {
        var settings = Options.Create(options ?? new RuleEngineOptions
        {
            BaseUrl = new Uri("https://rule-engine.test/"),
            Scope = "api://test/.default",
            Timeout = TimeSpan.FromSeconds(2),
        });
        return new RuleEngineClient(
            new HttpClient(this) { BaseAddress = settings.Value.BaseUrl },
            settings,
            circuit ?? new RuleEngineCircuit(settings, TimeProvider.System),
            Substitute.For<IApplicationCache>(),
            TimeProvider.System,
            NullLogger<RuleEngineClient>.Instance);
    }

    public static readonly JsonSerializerOptions Web = new(JsonSerializerDefaults.Web);
}
