using System.Net;
using System.Security.Claims;
using System.Text.Json;
using Microsoft.Extensions.Options;
using MyVedicStar.API.Contracts;
using MyVedicStar.Kundali.Business;
using MyVedicStar.Kundali.Integration.RuleEngine;
using MyVedicStar.Kundali.Shared;
using MyVedicStar.VedicProfiles.Shared;
using NSubstitute;
using NSubstitute.ExceptionExtensions;

namespace MyVedicStar.Kundali.Tests.Unit.RuleEngine;

/// <summary>
/// The yogas section end to end below the controller: the Kundali facade, Star's own yoga rules, the Rule Engine
/// adapter and its HTTP calls, against <see cref="FakeRuleEngine"/>. Covers the engine answering, the engine failing
/// (503, timeout, a throwing adapter) and the fallback to Star's own rules. The profile and chart are synthetic.
/// </summary>
public sealed class RuleEngineYogasIntegrationTests
{
    private static readonly CancellationToken Token = CancellationToken.None;
    private static readonly string[] NineGrahas = ["Sun", "Moon", "Mars", "Mercury", "Jupiter", "Venus", "Saturn", "Rahu", "Ketu"];
    private static readonly JsonSerializerOptions ApiJson = new() { PropertyNamingPolicy = JsonNamingPolicy.CamelCase };

    private readonly ClaimsPrincipal user = new(new ClaimsIdentity([], "test"));
    private readonly Guid profileId = Guid.NewGuid();

    private IKundaliFacade Facade(IKundaliRuleEngine ruleEngine)
    {
        var profiles = Substitute.For<IKundaliProfileReader>();
        profiles.GetRegisteredAccountIdAsync(user, Token).Returns(Guid.NewGuid());
        profiles.GetDisplayAsync(user, profileId, Token).Returns(new KundaliProfileDisplay(
            "Synthetic", new DateOnly(2001, 1, 1), BirthTimeMode.Known, new TimeOnly(12, 0), null, null, "Nowhere",
            0m, 0m, "Etc/UTC"));
        var metadata = Substitute.For<IKundaliAstronomyMetadataReader>();
        metadata.GetAsync(user, Token).Returns(new KundaliAstronomyMetadata(
            "analytical", "analytical", "Lahiri", "WholeSign", "Mean", "Sidereal"));
        var engine = Substitute.For<IKundaliCalculationEngine>();
        engine.Calculate(Arg.Any<KundaliEngineInput>()).Returns(new KundaliEngineResult(10, 10, 0, 0, null, null, null, [],
            NineGrahas.Select(g => new KundaliEngineGrahaPosition(g, 10, "Aries", null, false)).ToArray()));
        var yoga = Substitute.For<IKundaliYogaRules>();
        yoga.RulesVersion.Returns(MyVedicStar.Kundali.Calculation.Yogas.RulesVersion);
        yoga.Evaluate(Arg.Any<IReadOnlyDictionary<string, int>>(), Arg.Any<IReadOnlyDictionary<string, double>>()).Returns(call =>
        {
            var result = MyVedicStar.Kundali.Calculation.Yogas.Evaluate(call.Arg<IReadOnlyDictionary<string, int>>(),
                call.Arg<IReadOnlyDictionary<string, double>>());
            return new KundaliYogaEvaluation(result.RulesVersion, result.Assessments.Select(Map).ToArray(),
                result.Indeterminate.Select(Map).ToArray());
        });

        return KundaliTestProvider.Create()
            .With(profiles)
            .With(Substitute.For<IKundaliRepository>())
            .With(metadata)
            .With(engine)
            .With(yoga)
            .With(Substitute.For<IKundaliResultCache>())
            .With(ruleEngine)
            .BuildFacade();
    }

    private static KundaliYogaResult Map(MyVedicStar.Kundali.Calculation.Yogas.Assessment a) =>
        new(a.Code, a.Name, a.Scope, a.Status, a.Conditions.Select(c => new KundaliYogaConditionResult(c.Text, c.Truth)).ToArray(),
            a.Supporting, a.Opposing, a.Exceptions, a.Cancellations, a.Complete, a.Reason, a.UntestedComponents);

    private static readonly string[] StarCodes = [.. KundaliYogaCatalogue.Codes];

    [Fact]
    public async Task The_engine_decides_the_yogas_it_covers_with_its_interpretation_and_star_keeps_the_rest()
    {
        var fake = new FakeRuleEngine();

        var section = await Facade(fake.Client()).GetYogasAsync(user, profileId, Token);
        var all = section.Evaluated.Concat(section.NotEvaluated).ToArray();

        // One evaluation per tradition policy, each carrying that policy.
        Assert.Equal([FakeRuleEngine.Mahapurusha, FakeRuleEngine.Modern, FakeRuleEngine.Lunar],
            fake.EvaluationRequests.Select(r => r["traditionPolicyId"]!.GetValue<string>()).Order(StringComparer.Ordinal));

        var kemadruma = all.Single(a => a.Code == "kemadruma");
        Assert.Equal("satisfied", kemadruma.Status);
        Assert.StartsWith("Kemadruma yoga (Present)", kemadruma.Interpretation);
        Assert.Equal(["Second from moon empty", "Twelfth from moon empty"], kemadruma.Conditions.Select(c => c.Text));

        var hamsa = all.Single(a => a.Code == "hamsa");
        Assert.Equal("indeterminate", hamsa.Status);
        Assert.Equal(KundaliYogaSourceMessages.Reasons["birth-time-unknown"], hamsa.ReasonText);
        Assert.Equal(["Own or exaltation sign"], hamsa.Conditions.Select(c => c.Text)); // the undecided clause is not a condition

        var kaalSarp = all.Single(a => a.Code == "kaal-sarp");
        Assert.Equal("satisfied", kaalSarp.Status);

        Assert.Equal("not-satisfied", all.Single(a => a.Code == "sunapha").Status);
        // Nothing Star showed before disappears: its yogas the engine does not cover are still there, as Star's.
        foreach (var code in StarCodes)
            Assert.Contains(all, a => a.Code == code);
        Assert.Null(all.Single(a => a.Code == "gaja-kesari").Interpretation);
        Assert.DoesNotContain(all, a => a.Code.Contains("not-yet", StringComparison.Ordinal));

        // The serialised section still parses against the UI's own schema (UI main, before and after the UI change).
        var json = JsonSerializer.Serialize(KundaliYogasResponse.From(section), ApiJson);
        UiContractConformanceTests.AssertUiSchemaAccepts("kundali-yogas.ts", "kundaliYogasSchema", json, "yogas-rule-engine");
        Assert.Contains("\"ruleSetVersions\":[\"" + MyVedicStar.Kundali.Calculation.Yogas.RulesVersion + "\"]", json);
        Assert.Contains("\"interpretation\":\"Kemadruma yoga (Present)", json);
        Assert.Contains("\"reason\":\"" + KundaliYogaSourceMessages.Reasons["birth-time-unknown"] + "\"", json);

        // Content only: no provenance reaches the response, and none is fetched. A cold read is one policy list plus
        // one evaluation per policy; the per-rule catalog entries (sources, citations) are never asked for.
        foreach (var provenance in new[] { "\"source\"", "citation", "locator", "\"basis\"", "classical texts", "MVS-KB",
                     "ruleId", "\"release\"", "SRC-", "BJ1885", "BS1884" })
            Assert.DoesNotContain(provenance, json, StringComparison.OrdinalIgnoreCase);
        Assert.Equal(1 + 1 + 3, fake.Requests.Count);
        Assert.DoesNotContain(fake.Requests, r => r.Contains("/knowledge/catalog/Rule/", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Catalog_unavailable_falls_back_to_stars_own_yogas_and_skips_the_engine_during_the_cooldown()
    {
        var fake = new FakeRuleEngine { FailWith = HttpStatusCode.ServiceUnavailable };
        var client = fake.Client();
        var facade = Facade(client);

        var section = await facade.GetYogasAsync(user, profileId, Token);

        AssertStarOnly(section);
        var callsAfterFirst = fake.Calls;
        Assert.Equal(1, callsAfterFirst);

        // While the cooldown is open the engine is not called at all, so an outage does not slow every page.
        AssertStarOnly(await facade.GetYogasAsync(user, profileId, Token));
        Assert.Equal(callsAfterFirst, fake.Calls);
    }

    [Fact]
    public async Task An_engine_that_does_not_answer_in_time_falls_back_within_the_budget()
    {
        var fake = new FakeRuleEngine { Delay = TimeSpan.FromSeconds(30) };
        var client = fake.Client(new RuleEngineOptions
        {
            BaseUrl = new Uri("https://rule-engine.test/"),
            Scope = "api://test/.default",
            Timeout = TimeSpan.FromMilliseconds(200),
        });

        var started = DateTime.UtcNow;
        var section = await Facade(client).GetYogasAsync(user, profileId, Token);

        AssertStarOnly(section);
        Assert.True(DateTime.UtcNow - started < TimeSpan.FromSeconds(10), "the page must not wait for the engine");
    }

    [Fact]
    public async Task A_throwing_adapter_never_fails_the_section()
    {
        var broken = Substitute.For<IKundaliRuleEngine>();
        broken.EvaluateNatalAsync(Arg.Any<Guid>(), Arg.Any<KundaliRuleEngineChart>(), Arg.Any<CancellationToken>())
            .ThrowsAsync(new InvalidOperationException("adapter defect"));

        AssertStarOnly(await Facade(broken).GetYogasAsync(user, profileId, Token));
    }

    [Fact]
    public async Task The_flag_off_means_the_engine_is_never_called()
    {
        var fake = new FakeRuleEngine();
        var client = fake.Client(new RuleEngineOptions
        {
            Enabled = false,
            BaseUrl = new Uri("https://rule-engine.test/"),
            Scope = "api://test/.default",
        });

        AssertStarOnly(await Facade(client).GetYogasAsync(user, profileId, Token));
        Assert.Equal(0, fake.Calls);
    }

    private static void AssertStarOnly(KundaliYogasSection section)
    {
        var all = section.Evaluated.Concat(section.NotEvaluated).ToArray();
        Assert.Equal(StarCodes.Order(StringComparer.Ordinal), all.Select(a => a.Code).Order(StringComparer.Ordinal));
        Assert.All(all, a => Assert.Null(a.Interpretation));
    }

    [Fact]
    public void The_options_reject_a_missing_scope_and_accept_the_production_shape()
    {
        var bad = new RuleEngineOptions { BaseUrl = new Uri("https://rule-engine.test/") };
        Assert.NotEmpty(bad.Validate(new System.ComponentModel.DataAnnotations.ValidationContext(bad)));

        var good = new RuleEngineOptions
        {
            BaseUrl = new Uri("https://rule-engine.test"),
            Scope = "api://00000000-0000-0000-0000-000000000000/.default",
            ManagedIdentityClientId = Guid.Empty.ToString(),
        };
        Assert.Empty(good.Validate(new System.ComponentModel.DataAnnotations.ValidationContext(good)));
        _ = Options.Create(good);
    }
}
