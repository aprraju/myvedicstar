using System.Text.Json.Serialization;

namespace MyVedicStar.Kundali.Shared;

/// <summary>
/// KUN-14 interpretation section (api#54). One entry per domain, each carrying its own completeness, its own reason, and
/// the factors the text is allowed to refer to.
/// </summary>
/// <remarks>
/// <para><b>Why per-entry completeness and not a section footer.</b> A section-level caveat lets a caller render the
/// ready entries and never learn that another domain was never evaluated. The states a domain can be in are therefore
/// repeated on every entry, and the withheld and not-evaluated entries are enumerated one per domain rather than
/// omitted.</para>
///
/// <para><b>The distinction this contract exists to keep.</b> <c>withheld</c> means the engine evaluated the chart but the
/// product does not publish an interpretation of it (a capability gap or a refused claim). <c>not-evaluated</c> means
/// nothing was assessed at all. Collapsing the two into "absent" is the defect: absence cannot tell a reader whether the
/// astrologer looked and declined or never looked.</para>
///
/// <para><b>No varshaphal payload is invented here.</b> <see cref="KundaliVarshaphalSection"/> carries an annual chart
/// only when the engine computed one (api#210); every value in it is an engine value, and every value the engine withheld
/// is listed with its reason.</para>
/// </remarks>
public sealed record KundaliInterpretationsSection(
    long SourceRevision,
    string PromptVersion,
    string ModelProvenance,
    string Locale,
    string InterpretationLabel,
    IReadOnlyList<KundaliInterpretationEntry> Sections,
    IReadOnlyList<KundaliUnsupportedField> Unsupported);
/// <summary>One domain's interpretation, with the factors it was allowed to draw on.</summary>
/// <param name="Domain">One of <see cref="KundaliInterpretationDomains"/>.</param>
/// <param name="Status">One of <see cref="KundaliInterpretationStatuses"/>.</param>
/// <param name="Text">The interpretation, or null when <paramref name="Status"/> is not <c>ready</c>. Never a
/// placeholder sentence: a domain that is not ready says why in <paramref name="Reason"/> rather than in prose that
/// looks like content.</param>
/// <param name="Factors">Ids naming the structured facts the text refers to. Every id is present in the engine input for
/// this revision; anything the model cited that is not was stripped before this entry was published.</param>
/// <param name="Reason">Why the domain is not ready. Null exactly when <paramref name="Status"/> is
/// <c>ready</c>.</param>
/// <param name="UnknownFactorReferences">Factor ids the model cited that do not exist in the input. Reported, not
/// silently dropped: a run that cites invented facts is a quality signal about the prompt, not a property of the
/// response.</param>
public sealed record KundaliInterpretationEntry(
    string Domain,
    string Status,
    string? Text,
    IReadOnlyList<KundaliInterpretationFactor> Factors,
    string? Reason,
    IReadOnlyList<string> UnknownFactorReferences);

/// <summary>One structured factor the interpretation may refer to, identified by a stable id.</summary>
/// <param name="Id">Stable, machine-readable identifier (for example <c>graha:saturn:sign</c>). Never a display label.</param>
/// <param name="Description">A human-readable rendering of the factor, for clients that show the evidence.</param>
public sealed record KundaliInterpretationFactor(string Id, string Description);

/// <summary>The five interpretation domains KUN-14 publishes. Closed set: an unknown domain is rejected, never mapped
/// to a default.</summary>
public static class KundaliInterpretationDomains
{
    public const string Career = "career";
    public const string Marriage = "marriage";
    public const string Wellbeing = "wellbeing";
    public const string Finance = "finance";
    public const string Education = "education";

    public static readonly IReadOnlyList<string> All = [Career, Marriage, Wellbeing, Finance, Education];

    /// <summary>True when the text names a domain in the closed set.</summary>
    public static bool IsKnown(string? domain) =>
        domain is not null && All.Contains(domain, StringComparer.Ordinal);
}

/// <summary>The states an interpretation domain can be in. Closed set, with stable wire text.</summary>
public static class KundaliInterpretationStatuses
{
    /// <summary>An interpretation was produced for this domain.</summary>
    public const string Ready = "ready";

    /// <summary>The chart was produced, but no interpretation is published for this domain (capability gap, refused
    /// claim, or a failed narration).</summary>
    public const string Withheld = "withheld";

    /// <summary>Nothing was assessed: a required input or the provider was absent.</summary>
    public const string NotEvaluated = "not-evaluated";

    public static readonly IReadOnlyList<string> All = [Ready, Withheld, NotEvaluated];

    public static bool IsKnown(string? status) =>
        status is not null && All.Contains(status, StringComparer.Ordinal);
}

/// <summary>
/// Reasons an interpretation domain is not ready, as stable wire text.
/// </summary>
/// <remarks>
/// <c>withheld</c> and <c>not-evaluated</c> never share a reason string: the first is a statement about text that was
/// produced or attempted, the second about work that never happened. Reusing one text for both would put the
/// distinction back where this contract started.
/// </remarks>
public static class KundaliInterpretationReasons
{
    /// <summary>The AI narration failed for this domain on this run; the chart facts remain available.</summary>
    public const string GenerationFailed = "generation-failed";

    /// <summary>The AI provider is not enabled in this deployment.</summary>
    public const string AiDisabled = "ai-disabled";

    /// <summary>The text failed the content guardrail (diagnosis, treatment, guaranteed outcome).</summary>
    public const string ContentRejected = "content-rejected";

    /// <summary>Every factor the text cited was unknown, or the text was empty, so it could not be attributed to chart
    /// facts.</summary>
    public const string NoAttributableFactors = "no-attributable-factors";

    /// <summary>The profile's birth inputs are insufficient to assess this domain.</summary>
    public const string InputMissing = "input-missing";

    /// <summary>The domain needs a chart frame the engine does not publish yet.</summary>
    public const string CapabilityGap = "capability-gap";

    /// <summary>A domain in the closed set that this request did not ask about. Reported so the enumerable list never
    /// implies an assessment of a domain nobody requested; distinct from every withheld reason, which is a statement
    /// about work that did happen.</summary>
    public const string NotRequested = "not-requested";
}

/// <summary>
/// The varshaphal half of KUN-14: the annual chart, or why there is none.
/// </summary>
/// <remarks>
/// <see cref="Chart"/> is non-null exactly when <see cref="Available"/> is true. The two cannot disagree because the only
/// constructors are <see cref="Computed"/> and <see cref="Unavailable"/>.
/// </remarks>
/// <param name="Available">Whether an annual chart was computed.</param>
/// <param name="Reason">The stable wire reason, from <see cref="KundaliVarshaphalReasons"/>; <c>computed</c> when
/// available.</param>
/// <param name="Chart">The annual chart, or null when not available.</param>
public sealed record KundaliVarshaphalSection(bool Available, string Reason, KundaliAnnualChart? Chart = null)
{
    /// <summary>The section when no engine is configured.</summary>
    public static KundaliVarshaphalSection NotAvailable { get; } =
        new(false, KundaliVarshaphalReasons.EngineHasNoAnnualChart);

    /// <summary>A computed annual chart.</summary>
    public static KundaliVarshaphalSection Computed(KundaliAnnualChart chart) =>
        new(true, KundaliVarshaphalReasons.Computed, chart ?? throw new ArgumentNullException(nameof(chart)));

    /// <summary>No annual chart, for one of <see cref="KundaliVarshaphalReasons.All"/>.</summary>
    public static KundaliVarshaphalSection Unavailable(string reason) => new(false, reason);
}

/// <summary>
/// KUN-14 (api#210): one annual chart - the sidereal solar return for a year and the grahas at it.
/// </summary>
/// <param name="Year">The Gregorian year whose birthday the return falls on or beside.</param>
/// <param name="CompletedYears">Whole years completed at the return.</param>
/// <param name="SourceRevision">The profile revision the chart was computed from.</param>
/// <param name="ReturnInstantUtc">The solar-return instant.</param>
/// <param name="NatalSunSiderealLongitude">The natal sidereal solar longitude, in degrees.</param>
/// <param name="Ayanamsa">The ayanamsa the chart is reckoned in.</param>
/// <param name="AyanamsaDegrees">The ayanamsa at the return, in degrees.</param>
/// <param name="Grahas">Grahas whose longitude at the return the engine published.</param>
/// <param name="Withheld">Annual values the engine withheld, each with its reason.</param>
/// <param name="AnnualAscendantSiderealLongitude">The sidereal ascendant at the return for the birth place, when the
/// engine published it; otherwise <see cref="Withheld"/> names it.</param>
/// <param name="MunthaSign">The Muntha sign (natal ascendant sign advanced one sign per completed year), when the natal
/// ascendant is published; otherwise <see cref="Withheld"/> names it.</param>
/// <param name="YearLord">The lord of the year (Varsheshwara, Tajika Neelakanthi), when both ascendants and the seven
/// grahas are published; otherwise <see cref="Withheld"/> names it.</param>
public sealed record KundaliAnnualChart(
    int Year,
    int CompletedYears,
    long SourceRevision,
    DateTimeOffset ReturnInstantUtc,
    double NatalSunSiderealLongitude,
    string Ayanamsa,
    double AyanamsaDegrees,
    IReadOnlyList<KundaliAnnualGraha> Grahas,
    IReadOnlyList<KundaliUnsupportedField> Withheld,
    double? AnnualAscendantSiderealLongitude = null,
    string? MunthaSign = null,
    string? YearLord = null);

/// <summary>One graha at the solar return.</summary>
public sealed record KundaliAnnualGraha(string Graha, double SiderealLongitude, string Sign);

/// <summary>Why the annual-chart surface is unavailable. A closed set, so a second cause is added deliberately rather
/// than as a new free-form string.</summary>
public static class KundaliVarshaphalReasons
{
    /// <summary>The calculation engine produces no annual (solar-return) chart, so no annual facts exist to
    /// interpret.</summary>
    public const string EngineHasNoAnnualChart = "engine-has-no-annual-chart";

    /// <summary>api#210: no natal sidereal solar longitude is available, so there is no return to find.</summary>
    public const string NatalSunUnavailable = "natal-sun-unavailable";

    /// <summary>api#210: the solar-return search found no crossing inside the requested calendar year.</summary>
    public const string SolarReturnNotFound = "solar-return-not-found";

    /// <summary>api#210: the annual chart is not enabled for this profile.</summary>
    public const string NotEnabled = "not-enabled";

    /// <summary>api#210: the return is anchored on the birth instant, and this profile records no birth time.</summary>
    public const string BirthTimeUnknown = "birth-time-unknown";

    /// <summary>api#210: the return is anchored on the birth instant, and this profile's birth time is a window.</summary>
    public const string BirthTimeApproximate = "birth-time-approximate";

    /// <summary>The reason a computed section carries. Not a gap, so not in <see cref="All"/>.</summary>
    public const string Computed = "computed";

    public static readonly IReadOnlyList<string> All =
        [EngineHasNoAnnualChart, NatalSunUnavailable, SolarReturnNotFound, NotEnabled, BirthTimeUnknown,
         BirthTimeApproximate];
}

/// <summary>
/// api#210: the status of one stored Varshaphal (annual chart) for a profile and year.
/// </summary>
/// <remarks>
/// A closed set, and <c>Withheld</c> is deliberately distinct from <c>NotEvaluated</c>: the owner ruling requires that
/// "we computed this and are not publishing it" never serialises the same way as "we never assessed it". A client that
/// cannot tell those apart shows an empty annual chart where it should show a refusal, which is the exact failure the
/// original NotAvailable path existed to prevent.
/// </remarks>
public static class KundaliVarshaphalStatuses
{
    /// <summary>The annual chart was computed and is published for this year.</summary>
    public const string Ready = "ready";

    /// <summary>The chart was computed, but publication is withheld (a refused claim or a capability boundary). The row
    /// carries a reason; nothing is fabricated in its place.</summary>
    public const string Withheld = "withheld";

    /// <summary>Nothing was assessed for this year: a required input or the engine was absent.</summary>
    public const string NotEvaluated = "not-evaluated";

    public static readonly IReadOnlyList<string> All = [Ready, Withheld, NotEvaluated];

    public static bool IsKnown(string? status) =>
        status is not null && All.Contains(status, StringComparer.Ordinal);
}

/// <summary>
/// api#210: one stored Varshaphal. Persisted per (profile, sourceRevision, year) and read back rather than recomputed,
/// per the owner ruling.
/// </summary>
/// <remarks>
/// <para><c>Year</c> is the calendar year the solar return was sought in - the owner fixed the return type as
/// calendar-year, not a rolling 365-day window.</para>
/// <para><c>ReturnInstantUtc</c> is null exactly when the row is not <c>ready</c>; there is no placeholder instant, for
/// the same reason there is no placeholder text anywhere else in this contract.</para>
/// </remarks>
public sealed record KundaliVarshaphal(
    Guid ProfileId,
    long SourceRevision,
    int Year,
    string Status,
    string? Reason,
    DateTimeOffset? ReturnInstantUtc,
    double? NatalSunSiderealLongitude,
    string? Ayanamsa,
    DateTimeOffset ComputedAtUtc,
    Guid Id)
{
    /// <summary>A row the client may render as an annual chart.</summary>
    public bool IsPublishable => Status == KundaliVarshaphalStatuses.Ready && ReturnInstantUtc is not null;
}
