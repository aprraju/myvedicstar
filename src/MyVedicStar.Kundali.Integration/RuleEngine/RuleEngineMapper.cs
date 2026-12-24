using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using MyVedicStar.Kundali.Business;
using MyVedicStar.Kundali.Shared;

namespace MyVedicStar.Kundali.Integration.RuleEngine;

/// <summary>
/// Translates between Star's canonical chart/finding models and the Rule Engine's wire contract. Pure: no I/O, so the
/// mapping is unit-testable on its own.
/// </summary>
internal static class RuleEngineMapper
{
    private const string D1 = "D1";

    /// <summary>Star's reason for a value withheld because it has not passed its accuracy reference.</summary>
    private const string UnvalidatedReference = "unvalidated-reference";

    private static readonly HashSet<string> PlanetIds =
        new(["Sun", "Moon", "Mars", "Mercury", "Jupiter", "Venus", "Saturn", "Rahu", "Ketu"], StringComparer.Ordinal);

    /// <summary>The natal evaluation request for one tradition policy. Carries no personal data: the snapshot id is
    /// random and the settings hash covers conventions only.</summary>
    public static WireEvaluationRequest ToRequest(KundaliRuleEngineChart chart, string traditionPolicyId, string locale)
    {
        var conventions = new WireConventions("Sidereal", chart.Ayanamsa, chart.HouseSystem, chart.NodeConvention,
            chart.AspectPolicy);
        var ascendantReason = EngineReason(chart.AscendantWithheldReason ?? UnvalidatedReference);
        var planets = chart.Planets.Where(p => PlanetIds.Contains(p.Graha)).Select(ToPlanet).ToArray();

        return new WireEvaluationRequest(
            RuleEngineWire.ContractVersion,
            "Natal",
            traditionPolicyId,
            locale,
            new WireFactsSnapshot(
                Guid.NewGuid().ToString("N"),
                chart.CalculationEngineVersion,
                SettingsHash(conventions),
                chart.BirthTimePrecision,
                conventions,
                [new WireChart(D1, planets,
                    chart.AscendantLongitude is { } a ? WireFact<int>.Known(SignOf(a)) : WireFact<int>.Missing(ascendantReason),
                    chart.AscendantLongitude is { } l ? WireFact<double>.Known(Normalize(l)) : WireFact<double>.Missing(ascendantReason))],
                [],
                []));
    }

    private static WirePlanet ToPlanet(KundaliRuleEnginePlanet planet)
    {
        var withheld = EngineReason(planet.WithheldReason ?? UnvalidatedReference);
        var houseWithheld = EngineReason(planet.HouseWithheldReason ?? planet.WithheldReason
            ?? UnvalidatedReference);
        return new WirePlanet(
            planet.Graha,
            Fact(planet.Sign, withheld),
            planet.Longitude is { } longitude ? WireFact<double>.Known(Normalize(longitude)) : WireFact<double>.Missing(withheld),
            Fact(planet.House, houseWithheld),
            planet.Retrograde is { } retrograde ? WireFact<bool>.Known(retrograde) : null,
            planet.Combust is { } combust ? WireFact<bool>.Known(combust) : planet.Longitude is null ? WireFact<bool>.Missing(withheld) : null,
            Fact(planet.Nakshatra, withheld),
            Fact(planet.Pada, withheld));
    }

    private static WireFact<int> Fact(int? value, string reason) =>
        value is { } known ? WireFact<int>.Known(known) : WireFact<int>.Missing(reason);

    /// <summary>Star's kebab-case reason to the engine's reason code (<c>birth-time-unknown</c> to
    /// <c>BIRTH_TIME_UNKNOWN</c>).</summary>
    internal static string EngineReason(string starReason) =>
        starReason.Replace('-', '_').ToUpperInvariant();

    /// <summary>The engine's reason code to Star's kebab-case vocabulary.</summary>
    internal static string StarReason(string engineReason) =>
        engineReason.Replace('_', '-').ToLowerInvariant();

    /// <summary>
    /// One engine finding joined with its rendered interpretation, its decided formation clauses and the release's
    /// citations. Only clauses the rule author named are shown; the engine's derived sub-clause ids contain a dot.
    /// </summary>
    public static KundaliRuleEngineFinding ToFinding(WireFinding finding, IReadOnlyDictionary<string, WireEvidence> evidence,
        IReadOnlyDictionary<string, string> renderedBySection, RuleEngineRuleMetadata? metadata)
    {
        var clauses = (finding.EvidenceIds ?? [])
            .Select(id => evidence.GetValueOrDefault(id))
            .OfType<WireEvidence>()
            .Where(e => e.Role == "Formation" && e.ClauseId is { } clause && clause != "formation" && !clause.Contains('.')
                        && e.Result is "True" or "False")
            .Select(e => new KundaliRuleEngineClause(e.ClauseId!, e.Result == "True"))
            .ToArray();

        return new KundaliRuleEngineFinding(
            finding.RuleId,
            finding.VariantId,
            finding.State,
            metadata?.Modern ?? string.Equals(finding.VariantId, "MODERN", StringComparison.OrdinalIgnoreCase),
            renderedBySection.GetValueOrDefault($"finding:{finding.RuleId}/{finding.VariantId}"),
            (finding.ReasonCodes ?? []).Select(StarReason).ToArray(),
            (finding.UnavailableCapabilities ?? []).Select(FactLabel).Distinct(StringComparer.Ordinal).ToArray(),
            clauses,
            metadata?.Citations ?? []);
    }

    /// <summary><c>D1.PlanetHouse.Mars</c> to "Mars's house".</summary>
    internal static string FactLabel(string capability)
    {
        var parts = capability.Split('.');
        var group = parts.Length > 1 ? parts[1] : parts[0];
        if (!KundaliYogaSourceMessages.FactLabels.TryGetValue(group, out var format))
            return capability;
        return string.Format(CultureInfo.InvariantCulture, format, parts.Length > 2 ? parts[2] : string.Empty);
    }

    private static string SettingsHash(WireConventions conventions)
    {
        var text = string.Join('|', conventions.Zodiac, conventions.AyanamsaId, conventions.HouseSystem,
            conventions.NodeConvention, conventions.AspectPolicy);
        return Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(text)))[..16];
    }

    private static double Normalize(double longitude) => ((longitude % 360) + 360) % 360;

    private static int SignOf(double longitude) => (int)Math.Floor(Normalize(longitude) / 30.0) % 12;
}

/// <summary>What a release says about one rule that the evaluation response does not: its citations, and whether it
/// is a modern definition.</summary>
internal sealed record RuleEngineRuleMetadata(bool Modern, IReadOnlyList<KundaliYogaCitation> Citations);
