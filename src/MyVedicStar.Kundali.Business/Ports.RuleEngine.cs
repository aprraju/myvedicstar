namespace MyVedicStar.Kundali.Business;

/// <summary>
/// The MyVedicStar Rule Engine as a port: it evaluates the natal Yogas and Doshas of a reviewed knowledge release
/// against facts Star has already calculated. Business never sees the transport, the token or the wire contract.
/// </summary>
/// <remarks>
/// The call is best effort by design. Every failure (off, not configured, unreachable, timed out, no eligible release,
/// a contract error) is returned as <see cref="KundaliRuleEngineOutcome.Unavailable"/> with a reason code, never thrown,
/// so the yogas section falls back to Star's own rules and the page never fails because of the engine. Only
/// cancellation of the caller's own request propagates.
/// </remarks>
public interface IKundaliRuleEngine
{
    /// <summary>Evaluates every natal rule of the active release against <paramref name="chart"/>.</summary>
    /// <param name="accountId">Who asks. Never sent to the engine: all of Star shares one allowance there, so each
    /// account may use only a part of it.</param>
    /// <param name="chart">The chart to evaluate.</param>
    /// <param name="token">Cancels the caller's own request.</param>
    Task<KundaliRuleEngineOutcome> EvaluateNatalAsync(Guid accountId, KundaliRuleEngineChart chart, CancellationToken token);
}

/// <summary>
/// The facts Star sends: one D1 chart, no name, date, time, place or profile id. Each value is either known or carries
/// the reason it is withheld, so the engine reports "can't be determined" rather than deciding from a guess.
/// </summary>
/// <param name="CalculationEngineVersion">Star's engine version, echoed in the engine's provenance.</param>
/// <param name="BirthTimePrecision"><c>Exact</c>, <c>Approximate</c> or <c>Unknown</c>.</param>
/// <param name="Ayanamsa">Ayanamsa the longitudes were computed with (for example <c>Lahiri</c>).</param>
/// <param name="HouseSystem">House convention of <see cref="KundaliRuleEnginePlanet.House"/> (<c>WholeSign</c>).</param>
/// <param name="NodeConvention">Mean or true nodes (<c>MeanNode</c>).</param>
/// <param name="AspectPolicy">Aspect convention (<c>Parashari-WholeSign</c>).</param>
/// <param name="AscendantLongitude">Sidereal ascendant longitude; null when it is not published.</param>
/// <param name="AscendantWithheldReason">Star reason code when the ascendant is withheld.</param>
/// <param name="Planets">One entry per graha the engine published, withheld ones included.</param>
public sealed record KundaliRuleEngineChart(
    string CalculationEngineVersion,
    string BirthTimePrecision,
    string Ayanamsa,
    string HouseSystem,
    string NodeConvention,
    string AspectPolicy,
    double? AscendantLongitude,
    string? AscendantWithheldReason,
    IReadOnlyList<KundaliRuleEnginePlanet> Planets);

/// <summary>One graha's facts. A null value is explained by <see cref="WithheldReason"/> (position) or
/// <see cref="HouseWithheldReason"/> (house).</summary>
/// <param name="Graha">Sun, Moon, Mars, Mercury, Jupiter, Venus, Saturn, Rahu or Ketu.</param>
/// <param name="Sign">Zero-based sign (0 = Aries).</param>
/// <param name="Longitude">Sidereal longitude in [0, 360).</param>
/// <param name="House">Whole-sign house 1-12 from the published ascendant.</param>
/// <param name="Retrograde">Whether the graha's longitude is decreasing; null when not stated.</param>
/// <param name="Combust">Within the classical combustion orb of the Sun; null when it cannot be decided.</param>
/// <param name="Nakshatra">Zero-based nakshatra 0-26.</param>
/// <param name="Pada">Pada 1-4.</param>
/// <param name="WithheldReason">Star reason code when the position is withheld.</param>
/// <param name="HouseWithheldReason">Star reason code when the house is withheld.</param>
public sealed record KundaliRuleEnginePlanet(
    string Graha,
    int? Sign,
    double? Longitude,
    int? House,
    bool? Retrograde,
    bool? Combust,
    int? Nakshatra,
    int? Pada,
    string? WithheldReason,
    string? HouseWithheldReason);

/// <summary>The engine's answer, or why there is none.</summary>
public sealed record KundaliRuleEngineOutcome(
    bool IsAvailable,
    string? UnavailableReason,
    string? Release,
    IReadOnlyList<KundaliRuleEngineFinding> Findings)
{
    /// <summary>No answer; <paramref name="reason"/> is one of <see cref="KundaliRuleEngineUnavailableReasons"/>.</summary>
    public static KundaliRuleEngineOutcome Unavailable(string reason) => new(false, reason, null, []);

    /// <summary>The findings of <paramref name="release"/>.</summary>
    public static KundaliRuleEngineOutcome From(string release, IReadOnlyList<KundaliRuleEngineFinding> findings) =>
        new(true, null, release, findings);
}

/// <summary>Why the engine gave no answer. Logged, and never shown to the user: the page shows Star's own results.</summary>
public static class KundaliRuleEngineUnavailableReasons
{
    /// <summary>No base URL is configured on this host (development, tests).</summary>
    public const string NotConfigured = "not-configured";

    /// <summary>The feature flag is off.</summary>
    public const string Disabled = "disabled";

    /// <summary>The engine has no eligible catalog release (503 CatalogUnavailable).</summary>
    public const string CatalogUnavailable = "catalog-unavailable";

    /// <summary>The engine did not answer in time, could not be reached, or refused the call.</summary>
    public const string Unreachable = "unreachable";

    /// <summary>This account asked for too many new charts within a minute. Other accounts are not affected.</summary>
    public const string AccountLimit = "account-limit";

    /// <summary>Recent calls failed, so the engine is skipped for a short while.</summary>
    public const string CircuitOpen = "circuit-open";
}

/// <summary>
/// One rule outcome of the engine, already joined with what the page needs: the rendered interpretation and the tested
/// clauses. Content only: the engine's provenance (sources, citations, release lineage) stays in the engine.
/// </summary>
/// <param name="RuleId">Engine rule id, for example <c>YOGA_HAMSA</c>.</param>
/// <param name="VariantId">Variant, for example <c>BS1884</c>.</param>
/// <param name="State"><c>Present</c>, <c>Absent</c>, <c>Cancelled</c>, <c>Indeterminate</c> or <c>NotApplicable</c>.</param>
/// <param name="Interpretation">Rendered template text; the engine renders it for a present rule only.</param>
/// <param name="ReasonCodes">Engine reason codes, for example <c>BIRTH_TIME_UNKNOWN</c>.</param>
/// <param name="UnavailableCapabilities">Facts the rule needed and did not get, for example <c>D1.PlanetHouse.Mars</c>.</param>
/// <param name="Clauses">The tested clauses with a decided truth value, in evaluation order.</param>
public sealed record KundaliRuleEngineFinding(
    string RuleId,
    string VariantId,
    string State,
    string? Interpretation,
    IReadOnlyList<string> ReasonCodes,
    IReadOnlyList<string> UnavailableCapabilities,
    IReadOnlyList<KundaliRuleEngineClause> Clauses);

/// <summary>One tested clause: its authored id (for example <c>kendra-from-lagna</c>) and whether it held.</summary>
public sealed record KundaliRuleEngineClause(string ClauseId, bool Truth);
