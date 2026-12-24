using System.Globalization;
using MyVedicStar.Kundali.Shared;

namespace MyVedicStar.Kundali.Business;

/// <summary>
/// Combines Star's own yoga verdicts with the Rule Engine's. Where both decide the same yoga, the engine's verdict
/// replaces Star's (it carries a cited, reviewed rule); a yoga only Star decides is kept, so nothing disappears from the
/// page; a yoga only the engine decides is added.
/// </summary>
internal static class KundaliYogaSourceMerger
{
    private const string Natal = "natal";
    private const string Satisfied = "satisfied";
    private const string NotSatisfied = "not-satisfied";
    private const string Indeterminate = "indeterminate";

    private static readonly System.Text.CompositeFormat MissingFact =
        System.Text.CompositeFormat.Parse(KundaliYogaSourceMessages.MissingFactFormat);

    /// <summary>The source attached to every assessment Star decided itself.</summary>
    internal static readonly KundaliYogaSource StarSource =
        new(KundaliYogaSourceKinds.Star, KundaliYogaSourceBases.Calculation, null, null, null, null, []);

    /// <summary>Merges. With no engine answer the result is Star's own assessments, each labelled as Star's.</summary>
    public static (IReadOnlyList<KundaliYogaAssessment> Evaluated, IReadOnlyList<KundaliYogaAssessment> NotEvaluated)
        Merge(IReadOnlyList<KundaliYogaAssessment> starEvaluated, IReadOnlyList<KundaliYogaAssessment> starNotEvaluated,
            KundaliRuleEngineOutcome engine)
    {
        var byCode = new Dictionary<string, KundaliYogaAssessment>(StringComparer.Ordinal);
        var order = new List<string>();
        foreach (var assessment in starEvaluated.Concat(starNotEvaluated))
            Put(byCode, order, assessment with { Source = StarSource });

        if (engine.IsAvailable)
        {
            foreach (var finding in engine.Findings)
            {
                if (FromEngine(finding, engine.Release!) is { } assessment)
                    Put(byCode, order, assessment);
            }
        }

        var merged = order.Select(code => byCode[code]).ToArray();
        return (merged.Where(a => a.Status != Indeterminate).ToArray(),
            merged.Where(a => a.Status == Indeterminate).ToArray());
    }

    private static void Put(Dictionary<string, KundaliYogaAssessment> byCode, List<string> order,
        KundaliYogaAssessment assessment)
    {
        if (!byCode.ContainsKey(assessment.Code))
            order.Add(assessment.Code);
        byCode[assessment.Code] = assessment;
    }

    /// <summary>One engine finding as an assessment; null for a rule Star has no mapping for, or one outside scope.</summary>
    internal static KundaliYogaAssessment? FromEngine(KundaliRuleEngineFinding finding, string release)
    {
        if (!KundaliYogaCatalogue.RuleEngineRules.TryGetValue(finding.RuleId, out var rule))
            return null;

        var status = finding.State switch
        {
            "Present" => Satisfied,
            "Absent" or "Cancelled" => NotSatisfied,
            "Indeterminate" => Indeterminate,
            _ => null,
        };
        if (status is null)
            return null;

        var reasonCode = finding.ReasonCodes.Count > 0 ? finding.ReasonCodes[0] : null;
        var reason = status == Indeterminate ? KundaliYogaSourceMessages.ReasonFor(reasonCode) : null;
        var source = new KundaliYogaSource(
            KundaliYogaSourceKinds.RuleEngine,
            finding.Modern ? KundaliYogaSourceBases.Modern : KundaliYogaSourceBases.Classical,
            release,
            $"{finding.RuleId}/{finding.VariantId}",
            finding.Interpretation,
            reason,
            finding.Citations);

        return new KundaliYogaAssessment(
            rule.Code,
            rule.Name,
            Natal,
            status,
            Conditions(finding),
            [],
            [],
            [],
            finding.State == "Cancelled" ? [KundaliYogaSourceMessages.Cancelled] : [],
            status != Indeterminate,
            reasonCode,
            status == Indeterminate ? Untested(finding, reason!) : [],
            source);
    }

    /// <summary>The decided clauses in the rule's own words. A rule with no named clause shows one line for its
    /// formation, holding when the rule was formed.</summary>
    private static IReadOnlyList<KundaliYogaCondition> Conditions(KundaliRuleEngineFinding finding)
    {
        if (finding.Clauses.Count > 0)
            return finding.Clauses.Select(clause => new KundaliYogaCondition(Humanize(clause.ClauseId), clause.Truth)).ToArray();
        return finding.State switch
        {
            "Present" or "Cancelled" => [new KundaliYogaCondition(KundaliYogaSourceMessages.FormationAsCited, true)],
            "Absent" => [new KundaliYogaCondition(KundaliYogaSourceMessages.FormationAsCited, false)],
            _ => [],
        };
    }

    /// <summary>The missing facts, or the reason itself when the engine named none, so an undecided rule always says
    /// why.</summary>
    private static string[] Untested(KundaliRuleEngineFinding finding, string reason) =>
        finding.UnavailableCapabilities.Count == 0
            ? [reason]
            : finding.UnavailableCapabilities
                .Select(fact => string.Format(CultureInfo.InvariantCulture, MissingFact, fact))
                .ToArray();

    /// <summary><c>kendra-from-lagna</c> to "Kendra from lagna".</summary>
    internal static string Humanize(string clauseId)
    {
        var words = clauseId.Replace('-', ' ').Replace('_', ' ').Trim();
        return words.Length == 0 ? clauseId : char.ToUpperInvariant(words[0]) + words[1..];
    }
}
