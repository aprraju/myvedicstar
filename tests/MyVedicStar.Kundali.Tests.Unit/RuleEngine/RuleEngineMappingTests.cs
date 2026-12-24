using System.Text.Json;
using MyVedicStar.Kundali.Business;
using MyVedicStar.Kundali.Integration.RuleEngine;
using MyVedicStar.Kundali.Shared;
using MyVedicStar.VedicProfiles.Shared;
using NSubstitute;

namespace MyVedicStar.Kundali.Tests.Unit.RuleEngine;

/// <summary>
/// The chart Star sends to the Rule Engine and how the engine's findings come back: Star's chart to the canonical
/// facts (Business), the facts to the wire request (Integration), and a wire finding to Star's assessment. All
/// positions below are synthetic.
/// </summary>
public sealed class RuleEngineMappingTests
{
    private static readonly KundaliAstronomyMetadata Metadata =
        new("analytical", "analytical", "Lahiri", "WholeSign", "Mean", "Sidereal");

    private static KundaliEngineResult Chart(double? ascendant, params (string Graha, double? Longitude, bool? Retrograde)[] grahas) =>
        new(null, null, null, null, null, null, null, [],
            grahas.Select(g => new KundaliEngineGrahaPosition(g.Graha, g.Longitude,
                g.Longitude is { } l ? KundaliSigns.NameOf((int)(l / 30)) : null,
                g.Longitude is null ? KundaliUnsupportedReasons.UnvalidatedReference : null, g.Retrograde)).ToArray(),
            ascendant);

    private static IKundaliDignityRules CombustWithinTenDegrees()
    {
        var dignity = Substitute.For<IKundaliDignityRules>();
        dignity.IsCombust(Arg.Any<string>(), Arg.Any<double>(), Arg.Any<double>(), Arg.Any<bool>())
            .Returns(call => call.ArgAt<string>(0) is "Sun" or "Rahu" or "Ketu"
                ? false
                : Math.Abs(call.ArgAt<double>(1) - call.ArgAt<double>(2)) < 10);
        return dignity;
    }

    [Fact]
    public void Houses_are_whole_signs_from_the_published_ascendant_and_combustion_comes_from_the_dignity_rules()
    {
        // Ascendant in Cancer (100 deg); Jupiter in Libra (190 deg) is the 4th; Mars beside the Sun is combust.
        var chart = KundaliRuleEngineChartBuilder.Build(
            Chart(100, ("Sun", 15, false), ("Mars", 20, false), ("Jupiter", 190, false), ("Mercury", 40, null)),
            Metadata, BirthTimeMode.Known, "engine-1", CombustWithinTenDegrees());

        var jupiter = chart.Planets.Single(p => p.Graha == "Jupiter");
        Assert.Equal(6, jupiter.Sign);
        Assert.Equal(4, jupiter.House);
        Assert.False(jupiter.Combust);
        Assert.Equal(14, jupiter.Nakshatra); // 190 / 13.333 = 14.25: Swati
        Assert.Equal(1, jupiter.Pada);
        Assert.True(chart.Planets.Single(p => p.Graha == "Mars").Combust);
        // Mercury's orb depends on its motion, so without a stated motion combustion stays unknown.
        Assert.Null(chart.Planets.Single(p => p.Graha == "Mercury").Combust);
        Assert.Equal("Exact", chart.BirthTimePrecision);
        Assert.Equal("MeanNode", chart.NodeConvention);
    }

    [Fact]
    public void Without_an_exact_birth_time_houses_are_withheld_as_birth_time_unknown_and_withheld_grahas_are_named()
    {
        var chart = KundaliRuleEngineChartBuilder.Build(
            Chart(null, ("Sun", 15, false), ("Saturn", null, null)),
            Metadata, BirthTimeMode.Approximate, "engine-1", CombustWithinTenDegrees());

        var sun = chart.Planets.Single(p => p.Graha == "Sun");
        Assert.Null(sun.House);
        Assert.Equal(KundaliRuleEngineChartBuilder.BirthTimeUnknown, sun.HouseWithheldReason);
        var saturn = chart.Planets.Single(p => p.Graha == "Saturn");
        Assert.Null(saturn.Sign);
        Assert.Equal(KundaliRuleEngineChartBuilder.UnvalidatedReference, saturn.WithheldReason);
        Assert.Equal("Approximate", chart.BirthTimePrecision);
    }

    [Fact]
    public void The_wire_request_is_the_engines_contract_with_no_personal_data()
    {
        var chart = KundaliRuleEngineChartBuilder.Build(
            Chart(100, ("Sun", 15, false), ("Jupiter", 190, false), ("Saturn", null, null)),
            Metadata, BirthTimeMode.Known, "engine-1", CombustWithinTenDegrees());

        var json = JsonSerializer.SerializeToElement(RuleEngineMapper.ToRequest(chart, "POLICY-X", "en"), RuleEngineWire.Json);

        Assert.Equal("1.0", json.GetProperty("contractVersion").GetString());
        Assert.Equal("Natal", json.GetProperty("scope").GetString());
        Assert.Equal("POLICY-X", json.GetProperty("traditionPolicyId").GetString());
        Assert.False(json.TryGetProperty("asOfUtc", out _), "a natal request must omit asOfUtc");
        var facts = json.GetProperty("facts");
        Assert.Equal("Exact", facts.GetProperty("birthTimePrecision").GetString());
        Assert.Equal("Lahiri", facts.GetProperty("conventions").GetProperty("ayanamsaId").GetString());
        Assert.Equal("WholeSign", facts.GetProperty("conventions").GetProperty("houseSystem").GetString());
        Assert.Equal(0, facts.GetProperty("dashaPeriods").GetArrayLength());
        Assert.Equal(0, facts.GetProperty("transitFacts").GetArrayLength());

        var d1 = facts.GetProperty("charts")[0];
        Assert.Equal("D1", d1.GetProperty("chartId").GetString());
        Assert.Equal(3, d1.GetProperty("ascendantSign").GetProperty("value").GetInt32());
        var jupiter = d1.GetProperty("planetFacts").EnumerateArray().Single(p => p.GetProperty("planetId").GetString() == "Jupiter");
        Assert.Equal("Known", jupiter.GetProperty("house").GetProperty("availability").GetString());
        Assert.Equal(4, jupiter.GetProperty("house").GetProperty("value").GetInt32());
        Assert.False(jupiter.GetProperty("house").TryGetProperty("reasonCode", out _), "a known fact carries no reason");
        var saturn = d1.GetProperty("planetFacts").EnumerateArray().Single(p => p.GetProperty("planetId").GetString() == "Saturn");
        Assert.Equal("Missing", saturn.GetProperty("sign").GetProperty("availability").GetString());
        Assert.Equal("UNVALIDATED_REFERENCE", saturn.GetProperty("sign").GetProperty("reasonCode").GetString());
        Assert.False(saturn.GetProperty("sign").TryGetProperty("value", out _));

        // Nothing that identifies a person or a birth: no date, time, place, name or profile id is a member.
        var text = json.GetRawText();
        foreach (var forbidden in new[] { "birthDate", "birthTime\"", "latitude", "\"name\"", "profile", "timezone" })
            Assert.DoesNotContain(forbidden, text, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void A_wire_finding_keeps_only_the_authored_formation_clauses_and_joins_its_interpretation()
    {
        var finding = new WireFinding("YOGA_HAMSA", "BS1884", "POLICY-M", "Indeterminate",
            ["a", "b", "c", "d"], ["BIRTH_TIME_UNKNOWN"], ["D1.PlanetHouse.Jupiter", "D1.Combust.Jupiter"]);
        var evidence = new Dictionary<string, WireEvidence>
        {
            ["a"] = new("a", "Formation", "formation", "Unknown"),
            ["b"] = new("b", "Formation", "own-or-exaltation-sign", "True"),
            ["c"] = new("c", "Formation", "own-or-exaltation-sign.0", "True"),
            ["d"] = new("d", "Formation", "kendra-from-lagna", "Unknown"),
        };
        var mapped = RuleEngineMapper.ToFinding(finding, evidence, new Dictionary<string, string>());

        Assert.Equal([new KundaliRuleEngineClause("own-or-exaltation-sign", true)], mapped.Clauses);
        Assert.Equal(["birth-time-unknown"], mapped.ReasonCodes);
        Assert.Equal(["Jupiter's house", "Whether Jupiter is combust"], mapped.UnavailableCapabilities);
        Assert.Null(mapped.Interpretation);
    }

    [Fact]
    public void Merge_lets_the_engine_win_keeps_star_only_yogas_adds_engine_only_ones_and_skips_unmapped_rules()
    {
        var star = new KundaliYogaAssessment("kemadruma", "Kemadruma Yoga", "natal", "not-satisfied",
            [new KundaliYogaCondition("A graha next to the Moon", false)], [], [], [], [], true, null, []);
        var gaja = new KundaliYogaAssessment("gaja-kesari", "Gaja Kesari Yoga", "natal", "satisfied",
            [new KundaliYogaCondition("Jupiter in a kendra from the Moon", true)], [], [], [], [], true, null, []);
        var outcome = KundaliRuleEngineOutcome.From("MVS-KB-TEST",
        [
            new("YOGA_KEMADRUMA", "BJ1885", "Present", "Kemadruma yoga (Present): ...", [], [],
                [new("second-from-moon-empty", true)]),
            new("YOGA_HAMSA", "BS1884", "Indeterminate", null, ["birth-time-unknown"], ["Jupiter's house"], []),
            new("DOSHA_KAAL_SARP", "MODERN", "Present", "Kaal Sarp ...", [], [], []),
            new("DOSHA_MANGLIK", "MAN1904", "Cancelled", null, [], [], []),
            new("YOGA_UNMAPPED", "X", "Present", "x", [], [], []),
            new("YOGA_SASA", "BS1884", "NotApplicable", null, ["out-of-scope"], [], []),
        ]);

        var (evaluated, notEvaluated) = KundaliYogaSourceMerger.Merge([star, gaja], [], outcome);

        var kemadruma = evaluated.Single(a => a.Code == "kemadruma");
        Assert.Equal("satisfied", kemadruma.Status); // the engine's verdict replaces Star's
        Assert.Equal("Kemadruma yoga (Present): ...", kemadruma.Interpretation);
        Assert.Null(kemadruma.ReasonText);
        Assert.Equal([new KundaliYogaCondition("Second from moon empty", true)], kemadruma.Conditions);

        Assert.Equal(gaja, evaluated.Single(a => a.Code == "gaja-kesari")); // Star's own, unchanged
        Assert.Equal("Kaal Sarp ...", evaluated.Single(a => a.Code == "kaal-sarp").Interpretation);

        var manglik = evaluated.Single(a => a.Code == "manglik");
        Assert.Equal("not-satisfied", manglik.Status);
        Assert.Equal([KundaliYogaSourceMessages.Cancelled], manglik.Cancellations);
        Assert.Equal([new KundaliYogaCondition(KundaliYogaSourceMessages.Formation, true)], manglik.Conditions);

        var hamsa = Assert.Single(notEvaluated);
        Assert.Equal("hamsa", hamsa.Code);
        Assert.Equal("indeterminate", hamsa.Status);
        Assert.Equal(KundaliYogaSourceMessages.Reasons["birth-time-unknown"], hamsa.ReasonText);
        Assert.Null(hamsa.Interpretation);
        Assert.Equal(["Jupiter's house: not available"], hamsa.UntestedComponents);

        Assert.DoesNotContain(evaluated.Concat(notEvaluated), a => a.Code is "sasa" || a.Name.Contains("UNMAPPED", StringComparison.Ordinal));
    }

    [Fact]
    public void With_no_engine_answer_the_merge_is_stars_own_assessments_unchanged()
    {
        var gaja = new KundaliYogaAssessment("gaja-kesari", "Gaja Kesari Yoga", "natal", "satisfied",
            [new KundaliYogaCondition("Jupiter in a kendra from the Moon", true)], [], [], [], [], true, null, []);

        var (evaluated, notEvaluated) = KundaliYogaSourceMerger.Merge([gaja], [],
            KundaliRuleEngineOutcome.Unavailable(KundaliRuleEngineUnavailableReasons.CatalogUnavailable));

        Assert.Equal([gaja], evaluated);
        Assert.Empty(notEvaluated);
    }

    [Fact]
    public void No_star_wording_for_an_engine_verdict_refers_to_a_source()
    {
        var wording = KundaliYogaSourceMessages.Reasons.Values
            .Append(KundaliYogaSourceMessages.UnknownReason)
            .Append(KundaliYogaSourceMessages.Cancelled)
            .Append(KundaliYogaSourceMessages.Formation);
        foreach (var text in wording)
        {
            foreach (var word in new[] { "cited", "citation", "source", "classical", "modern", "text says", "page", "verse" })
                Assert.DoesNotContain(word, text, StringComparison.OrdinalIgnoreCase);
        }
    }

    [Fact]
    public void Every_mapped_engine_rule_has_a_family_the_ui_accepts()
    {
        foreach (var (code, _) in KundaliYogaCatalogue.RuleEngineRules.Values)
            Assert.True(MyVedicStar.API.Contracts.KundaliYogaAssessmentResponse.HasFamily(code), code);
    }
}
