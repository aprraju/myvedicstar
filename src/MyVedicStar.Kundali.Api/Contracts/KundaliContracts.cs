namespace MyVedicStar.API.Contracts;

/// <summary>Revision summary. Failure is reported as a stable reason code, never an engine message, so no internal
/// detail or personal data can appear in an error body.</summary>
public sealed record KundaliRevisionResponse(
    Guid RevisionId,
    long Revision,
    string Status,
    string? FailureReasonCode,
    string InputSnapshotHash,
    bool IsStale,
    bool IsPartial,
    string[] CompletedSections,
    KundaliProvenanceResponse Provenance,
    DateTimeOffset CreatedAtUtc,
    long? SupersededByRevision)
{
    public static KundaliRevisionResponse From(MyVedicStar.Kundali.Shared.KundaliRevisionSummary value) => new(
        value.RevisionId, value.Revision, value.Status.ToString(), value.FailureReasonCode, value.InputSnapshotHash,
        value.IsStale, value.IsPartial, value.CompletedSections.ToArray(), KundaliProvenanceResponse.From(value.Provenance),
        value.CreatedAtUtc, value.SupersededByRevision);
}

public sealed record KundaliProvenanceResponse(
    string EngineVersion, string EphemerisVersion, string RuleSetVersion, string TimezoneDataVersion, string Ayanamsa)
{
    public static KundaliProvenanceResponse From(MyVedicStar.Kundali.Shared.KundaliProvenance value) => new(
        value.EngineVersion, value.EphemerisVersion, value.RuleSetVersion, value.TimezoneDataVersion, value.Ayanamsa);
}

/// <summary>Module shell payload. <c>HasResult</c> is false when the profile has no Kundali yet, which is a valid
/// empty state rather than an error (KUN-01/KUN-02 shell contract).</summary>
/// <summary>
/// Module shell payload. `HasResult` is false when the profile has no Kundali yet, which is a valid empty state rather
/// than an error (KUN-01/KUN-02 shell contract). `IsCurrent`, `ProfileRevision`, `InputRevision` and `RevisionKey`
/// are the freshness envelope (KUN-21): a client renders a result only when `IsCurrent` is true, and keys its own cache
/// on `RevisionKey` - never on the aggregate id, which survives edits.
/// </summary>
public sealed record KundaliViewResponse(
    Guid ProfileId,
    Guid AggregateId,
    long AggregateRevision,
    bool HasResult,
    KundaliRevisionResponse? CurrentRevision,
    DateTimeOffset? CreatedAtUtc,
    DateTimeOffset? UpdatedAtUtc,
    long ProfileRevision,
    long InputRevision,
    bool IsCurrent,
    string? RevisionKey,
    KundaliSettingsResponse? Settings)
{
    public static KundaliViewResponse From(MyVedicStar.Kundali.Shared.KundaliView value) => new(
        value.Aggregate.ProfileId, value.Aggregate.Id, value.Aggregate.Revision, value.CurrentRevision is not null,
        value.CurrentRevision is null ? null : KundaliRevisionResponse.From(value.CurrentRevision),
        value.Aggregate.CreatedAtUtc == DateTimeOffset.MinValue ? null : value.Aggregate.CreatedAtUtc,
        value.Aggregate.UpdatedAtUtc == DateTimeOffset.MinValue ? null : value.Aggregate.UpdatedAtUtc,
        value.ProfileRevision, value.InputRevision, value.IsCurrent, value.RevisionKey,
        value.Settings is null ? null : KundaliSettingsResponse.From(value.Settings));
}

/// <summary>Effective settings under which a read should be interpreted. <c>Ayanamsa</c> affects calculation;
/// <c>ChartStyle</c> is presentation-only.</summary>
public sealed record KundaliSettingsResponse(string Ayanamsa, string ChartStyle)
{
    public static KundaliSettingsResponse From(MyVedicStar.Kundali.Shared.KundaliEffectiveSettings value) =>
        new(value.Ayanamsa, value.ChartStyle);
}

/// <summary>Freshness envelope of a section payload (KUN-21), so a cached copy always says which revision it describes.</summary>
public sealed record KundaliFreshnessResponse(
    Guid ProfileId,
    long ProfileRevision,
    string RevisionKey,
    string InputSnapshotHash,
    KundaliProvenanceResponse Provenance,
    DateTimeOffset AsOfUtc,
    DateTimeOffset? CurrentDashaExpiresAtUtc)
{
    public static KundaliFreshnessResponse? From(MyVedicStar.Kundali.Shared.KundaliResultFreshness value) =>
        value.RevisionKey.Length == 0
            ? null
            : new KundaliFreshnessResponse(value.ProfileId, value.ProfileRevision, value.RevisionKey,
                value.InputSnapshotHash, KundaliProvenanceResponse.From(value.Provenance), value.AsOfUtc,
                value.CurrentDashaExpiresAtUtc);
}

public sealed record KundaliPreferencesResponse(string ChartStyle, long Revision, DateTimeOffset? UpdatedAtUtc)
{
    public static KundaliPreferencesResponse From(MyVedicStar.Kundali.Shared.KundaliPreferences value) => new(
        value.ChartStyle, value.Revision, value.UpdatedAtUtc == DateTimeOffset.MinValue ? null : value.UpdatedAtUtc);
}

/// <summary>Replace payload carries the revision required for optimistic concurrency.</summary>
public sealed record SaveKundaliPreferencesRequest(string ChartStyle, long Revision);

/// <summary>KUN-14 interpretations response (api#54). Mirrors the shared section one field per field so the wire shape
/// cannot drift from the business contract.</summary>
public sealed record KundaliInterpretationsResponse(
    long SourceRevision,
    string PromptVersion,
    string ModelProvenance,
    string Locale,
    string InterpretationLabel,
    IReadOnlyList<KundaliInterpretationResponse> Sections,
    IReadOnlyList<KundaliUnsupportedResponse> Unsupported)
{
    public static KundaliInterpretationsResponse From(MyVedicStar.Kundali.Shared.KundaliInterpretationsSection value) =>
        new(value.SourceRevision, value.PromptVersion, value.ModelProvenance, value.Locale, value.InterpretationLabel,
            value.Sections.Select(KundaliInterpretationResponse.From).ToArray(),
            value.Unsupported.Select(KundaliUnsupportedResponse.From).ToArray());
}

/// <summary>One domain: its status, its reason, and the factors the text rests on. <c>text</c> is null unless
/// <c>status</c> is <c>ready</c>.</summary>
public sealed record KundaliInterpretationResponse(
    string Domain,
    string Status,
    string? Text,
    IReadOnlyList<KundaliInterpretationFactorResponse> Factors,
    string? Reason,
    IReadOnlyList<string> UnknownFactorReferences)
{
    public static KundaliInterpretationResponse From(MyVedicStar.Kundali.Shared.KundaliInterpretationEntry value) =>
        new(value.Domain, value.Status, value.Text,
            value.Factors.Select(KundaliInterpretationFactorResponse.From).ToArray(),
            value.Reason,
            value.UnknownFactorReferences.ToArray());
}

/// <summary>One citable fact, by stable id.</summary>
public sealed record KundaliInterpretationFactorResponse(string Id, string Description)
{
    public static KundaliInterpretationFactorResponse From(MyVedicStar.Kundali.Shared.KundaliInterpretationFactor value) =>
        new(value.Id, value.Description);
}

/// <summary>KUN-14 varshaphal, shaped for the UI contract (api#322, api#210).</summary>
/// <remarks>
/// <para>
/// The UI validates this payload against <c>kundali-varshaphal.ts</c>: a discriminated union on <c>availability</c>.
/// <c>computed</c> carries <c>chart</c> and no <c>reason</c>; every other availability carries <c>reason</c> and no
/// <c>chart</c>. Both properties are omitted when null, so the absent one is absent rather than <c>null</c>, which the
/// strict schema would reject.
/// </para>
/// <para>
/// Reasons are mapped onto the UI's closed <c>unsupportedReasonSchema</c>, not passed through: an unknown string fails the
/// client's safeParse and the section stops rendering at all.
/// </para>
/// </remarks>
public sealed record KundaliVarshaphalResponse(
    string Availability,
    [property: System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    string? Reason,
    [property: System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    KundaliVarshaphalChartResponse? Chart = null)
{
    public static KundaliVarshaphalResponse From(MyVedicStar.Kundali.Shared.KundaliVarshaphalSection value) =>
        value is { Available: true, Chart: { } chart }
            ? new("computed", null, KundaliVarshaphalChartResponse.From(chart))
            : new("unsupported", VarshaphalUnavailableReason(value.Reason));

    /// <summary>Maps the API's own varshaphal reason onto the UI's closed <c>unsupportedReasonValues</c>.</summary>
    private static string VarshaphalUnavailableReason(string apiReason) => apiReason switch
    {
        MyVedicStar.Kundali.Shared.KundaliVarshaphalReasons.BirthTimeUnknown => "birth-time-unknown",
        MyVedicStar.Kundali.Shared.KundaliVarshaphalReasons.BirthTimeApproximate => "birth-time-approximate",
        _ => "engine-unavailable"
    };
}

/// <summary>The annual chart on the wire: engine paths with engine-formatted values, and the withheld paths.</summary>
/// <param name="AnnualYear">The Varsha year.</param>
/// <param name="AnnualAscendant">The annual ascendant in the engine notation; omitted while it is withheld, and the
/// withheld list then names it.</param>
/// <param name="Values">One row per published annual value.</param>
/// <param name="Withheld">One row per withheld annual value, with its reason.</param>
/// <param name="Revision">The profile revision the chart was computed from, so the UI can tell it stale.</param>
public sealed record KundaliVarshaphalChartResponse(
    int AnnualYear,
    [property: System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    string? AnnualAscendant,
    IReadOnlyList<KundaliVarshaphalValueResponse> Values,
    IReadOnlyList<KundaliVarshaphalWithheldResponse> Withheld,
    string Revision)
{
    private static readonly System.Globalization.CultureInfo Invariant = System.Globalization.CultureInfo.InvariantCulture;

    public static KundaliVarshaphalChartResponse From(MyVedicStar.Kundali.Shared.KundaliAnnualChart chart)
    {
        var values = new List<KundaliVarshaphalValueResponse>
        {
            new("varshaphal/solar-return/instant-utc",
                chart.ReturnInstantUtc.ToUniversalTime().ToString("yyyy-MM-dd'T'HH:mm:ss'Z'", Invariant)),
            new("varshaphal/completed-years", chart.CompletedYears.ToString(Invariant)),
            new("varshaphal/natal/sun", Longitude(chart.NatalSunSiderealLongitude)),
            new("varshaphal/ayanamsa",
                $"{chart.Ayanamsa} {chart.AyanamsaDegrees.ToString("0.0000", Invariant)}°"),
        };
        values.AddRange(chart.Grahas.Select(graha => new KundaliVarshaphalValueResponse(
            $"varshaphal/annual/{graha.Graha.ToLowerInvariant()}", Longitude(graha.SiderealLongitude, graha.Sign))));

        var annualAscendant = chart.AnnualAscendantSiderealLongitude is { } ascendant ? Longitude(ascendant) : null;
        if (annualAscendant is not null)
            values.Add(new("varshaphal/annual/ascendant", annualAscendant));
        if (chart.MunthaSign is { } muntha)
            values.Add(new("varshaphal/annual/muntha", muntha));
        if (chart.YearLord is { } yearLord)
            values.Add(new("varshaphal/annual/year-lord", yearLord));

        return new KundaliVarshaphalChartResponse(chart.Year, annualAscendant, values,
            chart.Withheld.Select(field => new KundaliVarshaphalWithheldResponse(field.Path, WithheldReason(field.Reason)))
                .ToArray(),
            chart.SourceRevision.ToString(Invariant));
    }

    /// <summary><c>Cancer 27°41′12″</c>: the sign and the arc within it, to the arcsecond.</summary>
    private static string Longitude(double siderealLongitude, string? sign = null)
    {
        var normalized = ((siderealLongitude % 360d) + 360d) % 360d;
        var signName = sign ?? MyVedicStar.Kundali.Shared.KundaliSigns.NameOf((int)(normalized / 30d) % 12);
        var totalSeconds = (int)Math.Round((normalized % 30d) * 3600d);
        if (totalSeconds >= 30 * 3600) totalSeconds = (30 * 3600) - 1;
        return $"{signName} {totalSeconds / 3600}°{totalSeconds / 60 % 60:00}′{totalSeconds % 60:00}″";
    }

    /// <summary>Engine reasons onto the UI's closed enum; an engine gap with no UI code reads as engine-unavailable.</summary>
    private static string WithheldReason(string engineReason) => engineReason switch
    {
        "unvalidated-reference" => "unvalidated-reference",
        "requires-exact-birth-time" => "requires-exact-birth-time",
        "birth-time-unknown" => "birth-time-unknown",
        "birth-time-approximate" => "birth-time-approximate",
        _ => "engine-unavailable"
    };
}

/// <summary>One published annual value.</summary>
public sealed record KundaliVarshaphalValueResponse(string Path, string Value);

/// <summary>One withheld annual value and why.</summary>
public sealed record KundaliVarshaphalWithheldResponse(string Path, string Reason);

/// <summary>The published capability boundary (ADR-0016 section 3), returned as data.</summary>
public sealed record KundaliCapabilitiesResponse(
    int[] SupportedDivisionalCharts,
    int[] ProvisionalDivisionalCharts,
    string[] SupportedShadbalaComponents,
    string[] UnsupportedShadbalaComponents,
    string LunarNodeConvention,
    string AscendantConvention,
    DateOnly MinimumSupportedBirthDate,
    DateOnly MaximumSupportedBirthDate,
    /// <summary>KUN-15 support flag. Clients bind their comparison surface to this rather than to endpoint existence.</summary>
    bool SupportsAshtakootaComparison,
    /// <summary>Closed set of indeterminate reasons an Ashtakoota category may carry, so clients localize rather than
    /// hard-code server vocabulary.</summary>
    string[] AshtakootaComparisonIndeterminateReasons,
    string[] UnsupportedCapabilities,
    /// <summary>Closed set of section ids a report may request. Published so the client binds to these ids rather
    /// than asserting the server's structure.</summary>
    string[] ReportSections)
{
    public static KundaliCapabilitiesResponse From(MyVedicStar.Kundali.Shared.KundaliCapabilityReport value) => new(
        value.SupportedDivisionalCharts.ToArray(), value.ProvisionalDivisionalCharts.ToArray(),
        value.SupportedShadbalaComponents.ToArray(), value.UnsupportedShadbalaComponents.ToArray(),
        value.LunarNodeConvention, value.AscendantConvention, value.MinimumSupportedBirthDate,
        value.MaximumSupportedBirthDate, value.SupportsAshtakootaComparison,
        value.AshtakootaComparisonIndeterminateReasons.ToArray(), value.UnsupportedCapabilities.ToArray(),
        value.ReportSections.ToArray());
}

/// <summary>KUN-05 overview response. Every astrological block is nullable and, when null, its path appears in
/// <c>Unsupported</c> with a reason code - so a gap is always explained rather than silently absent.</summary>
public sealed record KundaliOverviewResponse(
    Guid ProfileId,
    KundaliBirthDetailsResponse BirthDetails,
    KundaliConventionsResponse Conventions,
    [property: System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    KundaliAscendantResponse? Ascendant,
    [property: System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    string? MoonSign,
    [property: System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    string? SunSign,
    [property: System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    KundaliDashaResponse? CurrentDasha,
    IReadOnlyList<KundaliPlacementResponse> KeyPlacements,
    IReadOnlyList<KundaliUnsupportedResponse> Unsupported,
    [property: System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    KundaliFreshnessResponse? Freshness)
{
    public static KundaliOverviewResponse From(MyVedicStar.Kundali.Shared.KundaliOverview value) => new(
        value.ProfileId,
        KundaliBirthDetailsResponse.From(value.BirthDetails),
        KundaliConventionsResponse.From(value.Conventions),
        value.Ascendant is null ? null : KundaliAscendantResponse.From(value.Ascendant),
        value.MoonSign,
        value.SunSign,
        value.CurrentDasha is null ? null : KundaliDashaResponse.From(value.CurrentDasha),
        value.KeyPlacements.Select(KundaliPlacementResponse.From).ToArray(),
        value.Unsupported.Select(KundaliUnsupportedResponse.From).ToArray(),
        KundaliFreshnessResponse.From(value.Freshness));
}


/// <summary>KUN-09 dashas. Period bounds are absolute UTC instants; <c>DisplayTimezone</c> names the zone to render
/// them in, so the client never guesses. <c>MoonLongitude</c> is published so the starting lord can be checked.</summary>
public sealed record KundaliDashaTimelineResponse(
    string System,
    string DisplayTimezone,
    [property: System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    double? MoonLongitude,
    [property: System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    DateTimeOffset? At,
    IReadOnlyList<KundaliDashaResponse> Mahadashas,
    IReadOnlyList<KundaliDashaResponse> PeriodPath,
    IReadOnlyList<KundaliUnsupportedResponse> Unsupported)
{
    public static KundaliDashaTimelineResponse From(MyVedicStar.Kundali.Shared.KundaliDashaTimeline value) => new(
        value.System,
        value.DisplayTimezone,
        value.MoonLongitude,
        value.At,
        value.Mahadashas.Select(KundaliDashaResponse.From).ToArray(),
        value.PeriodPath.Select(KundaliDashaResponse.From).ToArray(),
        value.Unsupported.Select(KundaliUnsupportedResponse.From).ToArray());
}



/// <summary>Dasha drill-down: <c>chain</c> is the periods the path selects (outermost first) and <c>periods</c> the
/// sub-periods of the last one. Bounds are UTC instants rendered in <c>displayTimezone</c>.</summary>
public sealed record KundaliDashaPeriodsResponse(
    string System,
    string DisplayTimezone,
    IReadOnlyList<int> Path,
    IReadOnlyList<KundaliDashaResponse> Chain,
    IReadOnlyList<KundaliDashaResponse> Periods,
    IReadOnlyList<KundaliUnsupportedResponse> Unsupported)
{
    public static KundaliDashaPeriodsResponse From(MyVedicStar.Kundali.Shared.KundaliDashaPeriods value) => new(
        value.System,
        value.DisplayTimezone,
        value.Path,
        value.Chain.Select(KundaliDashaResponse.From).ToArray(),
        value.Periods.Select(KundaliDashaResponse.From).ToArray(),
        value.Unsupported.Select(KundaliUnsupportedResponse.From).ToArray());
}

/// <summary>Gochar (transits of the nine grahas) against the natal chart. Fields that are unknown for this chart
/// are omitted, never null; <c>unsupported</c> says why.</summary>
public sealed record KundaliGocharResponse(
    DateTimeOffset At,
    string DisplayTimezone,
    string RulesVersion,
    [property: System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    string? NatalLagnaSign,
    [property: System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    string? NatalMoonSign,
    IReadOnlyList<KundaliGocharGrahaResponse> Grahas,
    [property: System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    KundaliTaraBalaResponse? Tara,
    [property: System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    KundaliChandraBalaResponse? ChandraBala,
    IReadOnlyList<KundaliUnsupportedResponse> Unsupported)
{
    public static KundaliGocharResponse From(MyVedicStar.Kundali.Shared.KundaliGocharSection value) => new(
        value.At, value.DisplayTimezone, value.RulesVersion, value.NatalLagnaSign, value.NatalMoonSign,
        value.Grahas.Select(graha => new KundaliGocharGrahaResponse(graha.Graha, graha.Sign, graha.Longitude,
            graha.Nakshatra, graha.Pada, graha.IsRetrograde, graha.HouseFromLagna, graha.HouseFromMoon,
            graha.SavBindus, graha.BavBindus)).ToArray(),
        value.Tara is { } tara
            ? new KundaliTaraBalaResponse(tara.JanmaNakshatra, tara.TransitNakshatra, tara.Position, tara.Name,
                tara.Quality)
            : null,
        value.ChandraBala is { } chandra ? new KundaliChandraBalaResponse(chandra.HouseFromMoon, chandra.Favourable) : null,
        value.Unsupported.Select(KundaliUnsupportedResponse.From).ToArray());
}

/// <summary>One transiting graha: sidereal longitude, nakshatra and pada, motion, whole-sign houses from the natal
/// Lagna and Moon, and the natal Ashtakavarga bindus of the transited sign.</summary>
public sealed record KundaliGocharGrahaResponse(
    string Graha,
    string Sign,
    double Longitude,
    string Nakshatra,
    int Pada,
    bool IsRetrograde,
    [property: System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    int? HouseFromLagna,
    int HouseFromMoon,
    [property: System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    int? SavBindus,
    [property: System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    int? BavBindus);

/// <summary>Tarabala of the transit Moon.</summary>
public sealed record KundaliTaraBalaResponse(string JanmaNakshatra, string TransitNakshatra, int Position,
    string Name, string Quality);

/// <summary>Chandrabala of the transit Moon.</summary>
public sealed record KundaliChandraBalaResponse(int HouseFromMoon, bool Favourable);

/// <summary>KUN-07 charts response. Style is absent by design: North/South/East render the same placements.</summary>
public sealed record KundaliChartsSectionResponse(
    string Divisional,
    string Method,
    IReadOnlyList<KundaliChartHouseResponse> Houses,
    KundaliChartPrecisionResponse Precision,
    /// <summary>The Lagna's sign in this divisional (UI contract <c>ascendantSign</c>, optional). Omitted, never null,
    /// when unknown: the schema rejects null and a missing Lagna draws no marker.</summary>
    [property: System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    string? AscendantSign = null)
{
    public static KundaliChartsSectionResponse From(MyVedicStar.Kundali.Shared.KundaliChartsSection value) => new(
        DivisionalName(value.Divisional),
        value.Method,
        value.Houses.Select(KundaliChartHouseResponse.From).ToArray(),
        KundaliChartPrecisionResponse.From(value.Precision),
        value.AscendantSign);

    /// <summary>
    /// Maps the divisional NUMBER the engine uses onto the UI schema's closed string enum (api#323).
    /// </summary>
    /// <remarks>
    /// <para>
    /// The schema's <c>divisionalChartValues</c> names the sixteen Shodashvarga charts as <c>D{n}</c> plus
    /// <c>BhavaChalit</c>; <c>BhavaChalit</c> has no number and is deliberately NOT
    /// mapped here - the app treats it as absent, not as a numeric division, so this endpoint cannot produce it.
    /// </para>
    /// <para>
    /// A value outside the enum is REFUSED, not snapped to a neighbour. Both sides are closed. Mapping to the nearest
    /// member would publish a chart labelled with a division that was never computed, so an unmapped number throws and
    /// names the value. Extending the schema, not this mapping, is the way to add one.
    /// </para>
    /// </remarks>
    public static string DivisionalName(int divisional) => divisional switch
    {
        1 => "D1",
        2 => "D2",
        3 => "D3",
        4 => "D4",
        7 => "D7",
        9 => "D9",
        10 => "D10",
        12 => "D12",
        16 => "D16",
        20 => "D20",
        24 => "D24",
        27 => "D27",
        30 => "D30",
        40 => "D40",
        45 => "D45",
        60 => "D60",
        _ => throw new InvalidOperationException(
            $"divisional {divisional} has no entry in the UI schema's closed divisionalChartValues enum; " +
            "refusing to map it to a different division. If it should be served, the schema must gain it first."),
    };
}

/// <summary>Bhava Chalit response (UI contract <c>kundali-bhavas.ts</c>). Unsupported carries only the discriminator,
/// the reason and the house system, as the schema requires.</summary>
public sealed record KundaliBhavasResponse(
    string Availability,
    [property: System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    string? Reason,
    string HouseSystem,
    [property: System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    string? RulesVersion,
    [property: System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    IReadOnlyList<KundaliBhavaResponse>? Bhavas,
    [property: System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    KundaliBhavaAspectsResponse? Aspects)
{
    public static KundaliBhavasResponse From(MyVedicStar.Kundali.Shared.KundaliBhavasSection value)
    {
        if (value.Bhavas.Count == 0)
        {
            return new KundaliBhavasResponse("unsupported",
                AvailabilityReason.From(value.Unsupported.FirstOrDefault()?.Reason), value.HouseSystem, null, null,
                null);
        }

        return new KundaliBhavasResponse("computed", null, value.HouseSystem, value.RulesVersion,
            value.Bhavas.Select(KundaliBhavaResponse.From).ToArray(),
            value.Aspects is null ? null : KundaliBhavaAspectsResponse.From(value.Aspects));
    }

    /// <summary>Four decimals, kept inside [0, 360): a value that rounds up to 360 is the start of the circle.</summary>
    internal static double Longitude(double value)
    {
        var rounded = Math.Round(value, 4);
        return rounded >= 360.0 ? rounded - 360.0 : rounded;
    }
}

public sealed record KundaliBhavaResponse(int Number, double StartLongitude, string StartSign, double MidLongitude,
    string MidSign, double EndLongitude, string EndSign, IReadOnlyList<string> Planets)
{
    public static KundaliBhavaResponse From(MyVedicStar.Kundali.Shared.KundaliBhava value) => new(value.Number,
        KundaliBhavasResponse.Longitude(value.StartLongitude), value.StartSign,
        KundaliBhavasResponse.Longitude(value.MidLongitude), value.MidSign,
        KundaliBhavasResponse.Longitude(value.EndLongitude), value.EndSign, value.Planets);
}

public sealed record KundaliBhavaAspectsResponse(string RulesVersion, IReadOnlyList<KundaliBhavaAspectRowResponse> Rows,
    IReadOnlyList<KundaliBhavaAspectGapResponse> Unsupported)
{
    public static KundaliBhavaAspectsResponse From(MyVedicStar.Kundali.Shared.KundaliBhavaAspects value) => new(
        value.RulesVersion,
        value.Rows.Select(row => new KundaliBhavaAspectRowResponse(row.Planet, row.Nature, row.Virupas)).ToArray(),
        value.Unsupported
            .Select(gap => new KundaliBhavaAspectGapResponse(gap.Path, AvailabilityReason.From(gap.Reason)))
            .ToArray());
}

public sealed record KundaliBhavaAspectRowResponse(string Planet, string Nature, IReadOnlyList<double> Virupas);

public sealed record KundaliBhavaAspectGapResponse(string Planet, string Reason);

/// <summary>Shodashvarga response (UI contract <c>kundali-vargas.ts</c>): each entry is a full chart response.</summary>
public sealed record KundaliVargasResponse(IReadOnlyList<KundaliChartsSectionResponse> Vargas)
{
    public static KundaliVargasResponse From(MyVedicStar.Kundali.Shared.KundaliVargasSection value) =>
        new(value.Vargas.Select(KundaliChartsSectionResponse.From).ToArray());
}

public sealed record KundaliChartHouseResponse(string Sign, IReadOnlyList<KundaliChartPlacementResponse> Placements)
{
    public static KundaliChartHouseResponse From(MyVedicStar.Kundali.Shared.KundaliChartHouse value) => new(
        value.Sign, value.Placements.Select(KundaliChartPlacementResponse.From).ToArray());
}

/// <summary>One placement. The UI contract names the arc within the sign <c>degree</c>.</summary>
public sealed record KundaliChartPlacementResponse(
    string Planet,
    string Sign,
    [property: System.Text.Json.Serialization.JsonPropertyName("degree")] decimal DegreeWithinSign)
{
    public static KundaliChartPlacementResponse From(MyVedicStar.Kundali.Shared.KundaliChartPlacement value) =>
        new(value.Planet, value.Sign, value.DegreeWithinSign);
}

/// <summary>Chart precision in the UI's vocabulary: the business layer's <c>validated</c> is the UI's <c>computed</c>
/// (every published placement passed the reference gate) and <c>provisional</c> (D60) is the UI's <c>approximate</c>. A null reason is omitted, because the schema rejects null.
/// </summary>
public sealed record KundaliChartPrecisionResponse(
    string Status,
    [property: System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    string? Reason)
{
    public static KundaliChartPrecisionResponse From(MyVedicStar.Kundali.Shared.KundaliChartPrecision value) =>
        new(value.Status switch
        {
            "validated" => "computed",
            "provisional" => "approximate",
            _ => value.Status
        }, value.Reason);
}



/// <summary>KUN-08 planets response, shaped for the UI contract (<c>kundali-planets.ts</c>).</summary>
/// <remarks>
/// <para>The UI's closed vocabularies are lower-case: planet <c>sun</c>, dignity <c>own-sign</c>, aspect type
/// <c>full</c>. A field the calculation could not produce is omitted and named in that planet's own
/// <c>unsupported</c>, never sent as null (the schema rejects null, and the whole section failed to parse in
/// production). A graha with no position is still listed, carrying only its reason, so it is explained rather than
/// silently absent.</para>
/// <para>Aspects: the business layer reports the SIGNS a graha aspects (Parashari, whole-sign). The UI contract names
/// the GRAHAS aspected, so each aspected sign resolves to the placed grahas occupying it, as a full aspect. A sign
/// with no placed graha yields no aspect.</para>
/// </remarks>
public sealed record KundaliPlanetsSectionResponse(
    string HouseSystem,
    string AspectMethod,
    KundaliRuleCapabilitiesResponse Rules,
    IReadOnlyList<KundaliPlanetDetailResponse> Planets,
    IReadOnlyList<KundaliUnsupportedResponse> Unsupported)
{
    /// <summary>The Lagna's row for a planet table; omitted when the ascendant was withheld.</summary>
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public KundaliLagnaDetailResponse? Ascendant { get; init; }

    public static KundaliPlanetsSectionResponse From(MyVedicStar.Kundali.Shared.KundaliPlanetsSection value)
    {
        var placed = value.Planets.ToArray();
        var withheld = value.Unsupported
            .Where(field => field.Path.StartsWith(PlanetPathPrefix, StringComparison.Ordinal)
                && PlanetNames.Contains(field.Path[PlanetPathPrefix.Length..]))
            .Select(field => KundaliPlanetDetailResponse.Withheld(field.Path[PlanetPathPrefix.Length..], field.Reason));

        return new(
            value.HouseSystem,
            value.AspectMethod,
            KundaliRuleCapabilitiesResponse.From(value.Rules),
            placed.Select(planet => KundaliPlanetDetailResponse.From(planet, placed))
                .Concat(withheld)
                .ToArray(),
            value.Unsupported.Select(KundaliUnsupportedResponse.From).ToArray())
        {
            Ascendant = value.Ascendant is { } lagna
                ? new KundaliLagnaDetailResponse(lagna.Longitude, lagna.Sign, lagna.DegreeInSign, lagna.Nakshatra,
                    lagna.Pada, lagna.SignLord.ToLowerInvariant(), lagna.NakshatraLord.ToLowerInvariant())
                : null
        };
    }

    private const string PlanetPathPrefix = "Planets.";

    private static readonly HashSet<string> PlanetNames = new(StringComparer.Ordinal)
        { "Sun", "Moon", "Mars", "Mercury", "Jupiter", "Venus", "Saturn", "Rahu", "Ketu" };
}

public sealed record KundaliRuleCapabilitiesResponse(
    IReadOnlyList<string> DignityStates,
    IReadOnlyList<string> AspectMethodIds,
    IReadOnlyList<string> BodiesWithPositions,
    IReadOnlyList<string> BodiesWithoutPositions)
{
    public static KundaliRuleCapabilitiesResponse From(MyVedicStar.Kundali.Shared.KundaliRuleCapabilities value) =>
        new(value.DignityStates.ToArray(), value.AspectMethodIds.ToArray(),
            value.BodiesWithPositions.ToArray(), value.BodiesWithoutPositions.ToArray());
}

public sealed record KundaliPlanetDetailResponse(
    string Planet,
    [property: System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    double? Longitude,
    [property: System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    string? Sign,
    [property: System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    decimal? DegreeInSign,
    [property: System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    string? Nakshatra,
    [property: System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    int? Pada,
    [property: System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    int? House,
    [property: System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    bool? Retrograde,
    [property: System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    bool? Combust,
    [property: System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    string? Dignity,
    [property: System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    IReadOnlyList<KundaliPlanetAspectResponse>? Aspects,
    IReadOnlyList<KundaliUnsupportedResponse> Unsupported)
{
    /// <summary>Ruler of the occupied sign, as a planet id (<c>mars</c>).</summary>
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public string? SignLord { get; init; }

    /// <summary>Vimshottari lord of the occupied nakshatra, as a planet id.</summary>
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public string? NakshatraLord { get; init; }

    /// <summary>Whole-sign houses lorded, from the Lagna. Omitted without one; empty for the nodes.</summary>
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public IReadOnlyList<int>? LordOfHouses { get; init; }

    /// <summary>Whole-sign houses fully aspected (Parashari), from the Lagna. Omitted without one.</summary>
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public IReadOnlyList<int>? AspectedHouses { get; init; }

    /// <summary>Signs fully aspected (whole sign), in house order from the graha. Needs no Lagna.</summary>
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public IReadOnlyList<string>? AspectedSigns { get; init; }

    /// <summary>Placed grahas (ids) whose whole-sign aspect falls on this graha's sign.</summary>
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public IReadOnlyList<string>? AspectedBy { get; init; }

    /// <summary>Other placed grahas (ids) in the same sign.</summary>
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public IReadOnlyList<string>? Conjunctions { get; init; }

    /// <summary>Angular distance from the Sun, degrees [0, 180]; omitted for the Sun.</summary>
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public double? SunDistance { get; init; }

    /// <summary>The combustion orb applied, degrees; omitted for the Sun, the nodes and an unknown motion.</summary>
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public double? CombustionOrb { get; init; }

    /// <summary>Relationship towards the sign lord; omitted in own sign, for the nodes, or with the lord unplaced.</summary>
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public KundaliSignLordRelationResponse? SignLordRelation { get; init; }

    /// <summary>One placed graha. <paramref name="placed"/> is every placed graha, to resolve aspected signs.</summary>
    public static KundaliPlanetDetailResponse From(MyVedicStar.Kundali.Shared.KundaliPlanetDetail value,
        IReadOnlyList<MyVedicStar.Kundali.Shared.KundaliPlanetDetail> placed)
    {
        var id = value.Planet.ToLowerInvariant();
        var unsupported = new List<KundaliUnsupportedResponse>();
        // House needs the published ascendant; without it the house is withheld. Retrograde is absent only when the graha
        // provider stated no motion, and combustion only when the Sun or that motion is unknown.
        if (value.Nakshatra is null) unsupported.Add(new($"planets/{id}/nakshatra", "engine-unavailable"));
        if (value.Pada is null) unsupported.Add(new($"planets/{id}/pada", "engine-unavailable"));
        if (value.House is null) unsupported.Add(new($"planets/{id}/house", "unvalidated-reference"));
        if (value.Retrograde is null) unsupported.Add(new($"planets/{id}/retrograde", "engine-unavailable"));
        if (value.Combust is null) unsupported.Add(new($"planets/{id}/combust", "engine-unavailable"));

        var aspects = value.Aspects
            .SelectMany(aspect => placed.Where(other => other.Planet != value.Planet && other.Sign == aspect.To))
            .Select(other => new KundaliPlanetAspectResponse(other.Planet.ToLowerInvariant(), "full"))
            .Distinct()
            .ToArray();

        return new(id, value.Longitude, value.Sign, value.DegreeInSign, value.Nakshatra, value.Pada, value.House,
            value.Retrograde, value.Combust, DignityId(value.Dignity), aspects, unsupported)
        {
            SignLord = value.SignLord?.ToLowerInvariant(),
            NakshatraLord = value.NakshatraLord?.ToLowerInvariant(),
            LordOfHouses = value.LordOfHouses,
            AspectedHouses = value.AspectedHouses,
            AspectedSigns = value.AspectedSigns,
            AspectedBy = value.AspectedBy?.Select(name => name.ToLowerInvariant()).ToArray(),
            Conjunctions = value.Conjunctions?.Select(name => name.ToLowerInvariant()).ToArray(),
            SunDistance = value.SunDistance,
            CombustionOrb = value.CombustionOrb,
            SignLordRelation = value.SignLordRelation is { } relation
                ? new KundaliSignLordRelationResponse(relation.Natural, relation.Temporal, relation.Compound)
                : null
        };
    }

    /// <summary>A graha with no position: listed with its reason and nothing else.</summary>
    public static KundaliPlanetDetailResponse Withheld(string planet, string reason)
    {
        var id = planet.ToLowerInvariant();
        return new(id, null, null, null, null, null, null, null, null, null, null,
            [new($"planets/{id}", UnsupportedReason(reason))]);
    }

    /// <summary>The UI's dignity vocabulary. An unrecognised state is omitted rather than sent as a value it rejects.</summary>
    private static string? DignityId(string dignity) => dignity switch
    {
        "Exalted" => "exalted",
        "Moolatrikona" => "moolatrikona",
        "Own" => "own-sign",
        "Friendly" => "friendly",
        "Neutral" => "neutral",
        "Enemy" => "enemy",
        "Debilitated" => "debilitated",
        _ => null
    };

    /// <summary>The per-field reason set the UI accepts; anything else is the engine being unable to supply it.</summary>
    private static string UnsupportedReason(string reason) => reason switch
    {
        "birth-time-unknown" or "birth-time-approximate" or "requires-exact-birth-time" or "unvalidated-reference"
            => reason,
        _ => "engine-unavailable"
    };
}

public sealed record KundaliPlanetAspectResponse(string To, string Type);

/// <summary>Natural (<c>friend|neutral|enemy</c>), temporal (<c>friend|enemy</c>) and compound
/// (<c>great-friend..great-enemy</c>) relationship towards the sign lord.</summary>
public sealed record KundaliSignLordRelationResponse(string Natural, string Temporal, string Compound);

/// <summary>The Lagna's planet-table row. Lords are planet ids (<c>mars</c>), as in the planet rows.</summary>
public sealed record KundaliLagnaDetailResponse(
    double Longitude,
    string Sign,
    decimal DegreeInSign,
    string Nakshatra,
    int Pada,
    string SignLord,
    string NakshatraLord);



/// <summary>KUN-11 ashtakavarga response. <c>RulesVersion</c> identifies the tables used; <c>Sarva</c> is derived from
/// <summary>KUN-11 Ashtakavarga section, shaped for the UI contract (api#308).</summary>
/// <remarks>
/// The UI's <c>kundali-ashtakavarga.ts</c> requires <c>bhinna</c> as an array of rows (the API sent a dictionary),
/// twelve sign values per row, plus <c>availability</c>, <c>legend</c> and reconciled totals. The old shape failed
/// <c>safeParse</c>, which is why the section never rendered.
/// </remarks>
/// <summary>
/// Maps an engine unsupported-reason onto the UI's closed assessment-reason enum (api#311).
/// </summary>
/// <remarks>
/// <para>
/// The UI schema's <c>assessmentReasonValues</c> is a closed enum of fourteen. The engine's vocabulary is different and
/// has values the enum does not - <c>unvalidated-reference</c> most importantly. Sending an unknown string makes the
/// UI transport reject the payload on <c>safeParse</c>, which is how these sections stopped rendering before api#308,
/// so a raw pass-through is not an option.
/// </para>
/// <para>
/// <c>unvalidated-reference</c> maps to <c>unknown</c> - <b>never</b> to <c>birth-time-unknown</c>. The facade comment
/// at KundaliFacade.cs explains why: an unvalidated ascendant is not an inexact birth time, and labelling it so tells a
/// user to fix a birth time that is already correct. <c>unknown</c> loses specificity but does not lie; the enum will
/// gain an <c>unvalidated-reference</c> value in a UI story, at which point this mapping becomes a pass-through.
/// </para>
/// </remarks>
public static class AvailabilityReason
{
    /// <summary>The UI enum's members, which are the only values this API may send.</summary>
    private static readonly HashSet<string> Known = new(StringComparer.Ordinal)
    {
        "engine-unavailable", "rule-not-implemented", "rule-set-version-missing", "postponed",
        "not-in-scope", "storage-disabled", "birth-time-unknown", "birth-time-approximate",
        "birth-data-incomplete", "chart-style-unsupported", "transit-data-unavailable",
        "reference-date-invalid", "unvalidated-reference", "reconciliation-failed", "unknown"
    };

    /// <summary>Maps one engine reason onto the closed UI enum, falling back to <c>unknown</c>.</summary>
    public static string From(string? engineReason)
    {
        if (string.IsNullOrWhiteSpace(engineReason)) return "unknown";
        if (Known.Contains(engineReason)) return engineReason;
        // not-yet-active, no-interval-in-span, outside-dasha-span and any future engine value all land here
        // (unvalidated-reference joined the UI enum in ui#179 and is passed through). Specificity is lost; the payload stays parseable and the message stays true.
        return "unknown";
    }
}

public sealed record KundaliAshtakavargaResponse(
    string Availability,
    [property: System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    string? Reason,
    [property: System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    string? RulesVersion,
    [property: System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    IReadOnlyList<KundaliAshtakavargaBhinnaRow>? Bhinna,
    [property: System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    IReadOnlyList<int>? Sarva,
    [property: System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    KundaliAshtakavargaTotalsResponse? Totals,
    [property: System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    KundaliAshtakavargaLegendResponse? Legend,
    [property: System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    IReadOnlyList<string>? WeakSigns = null,
    [property: System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    IReadOnlyList<KundaliPrastaraResponse>? Prastara = null)
{
    /// <summary>The UI's lowercase sign keys, index 0 = Aries.</summary>
    private static readonly string[] SignKeys =
    [
        "aries", "taurus", "gemini", "cancer", "leo", "virgo",
        "libra", "scorpio", "sagittarius", "capricorn", "aquarius", "pisces"
    ];

    /// <summary>The UI's contributor order: the seven grahas, then the Lagna.</summary>
    private static readonly string[] ContributorOrder =
        ["Sun", "Moon", "Mars", "Mercury", "Jupiter", "Venus", "Saturn", "Ascendant"];

    public static KundaliAshtakavargaResponse From(MyVedicStar.Kundali.Shared.KundaliAshtakavargaSection value)
    {
        var bhinna = value.Bhinna
            .Select(pair => new KundaliAshtakavargaBhinnaRow(
                PlanetName(pair.Key),
                pair.Value.ToArray(),
                pair.Value.Sum()))
            .ToArray();

        // api#311: the facade returns this exact shape when sign references are incomplete - empty Bhinna/Sarva with
        // two UnvalidatedReference entries. Serialising that as "computed" told the UI the table was built and simply
        // happened to be empty.
        var unavailable = bhinna.Length == 0 && value.Sarva.Count == 0 && value.Unsupported.Count > 0;
        var availability = unavailable ? "unsupported" : "computed";
        var reason = unavailable ? AvailabilityReason.From(value.Unsupported[0].Reason) : null;

        if (unavailable)
        {
            // api#316: only the discriminator and the reason. The UI schema enforces the full payload solely when
            // availability is computed; sending empty arrays alongside unsupported fails safeParse with too_small
            // on sarva (expected exactly 12) and the section errors again.
            return new KundaliAshtakavargaResponse(availability, reason, null, null, null, null, null);
        }

        return new KundaliAshtakavargaResponse(
            availability,
            reason,
            value.RulesVersion,
            bhinna,
            value.Sarva.ToArray(),
            KundaliAshtakavargaTotalsResponse.From(value.Totals),
            new KundaliAshtakavargaLegendResponse(value.RulesVersion, "Sarvashtakavarga",
                value.StrongThreshold is { } note
                    ? $"A sign with {note} or more Sarvashtakavarga bindus is strong; fewer is weak (B.V. Raman, Ashtakavarga System of Prediction)."
                    : null),
            value.StrongThreshold is { } threshold
                ? value.Sarva.Select((total, sign) => (total, sign)).Where(pair => pair.total < threshold)
                    .Select(pair => SignKeys[pair.sign]).ToArray()
                : null,
            value.Prastara?.Select(pair => new KundaliPrastaraResponse(PlanetName(pair.Key),
                ContributorOrder.Select(contributor => new KundaliPrastaraRowResponse(
                    contributor.ToLowerInvariant(), pair.Value[contributor])).ToArray())).ToArray());
    }

    /// <summary>
    /// Maps an engine planet name onto the UI schema's planet enum, which is lowercase (api#312).
    /// </summary>
    /// <remarks>
    /// <para>
    /// The engine's own casing (<c>Ashtakavarga.ScoredPlanets</c> = "Sun", "Moon", ...) stays internal. The schema's
    /// <c>ashtakavargaPlanetValues</c> is a closed lowercase enum, and <c>totals.perPlanet</c> is a partialRecord over
    /// that same enum, so both the row key and the totals key must be normalised - fixing one and not the other still
    /// fails <c>safeParse</c>, with <c>unrecognized_keys</c> on perPlanet.
    /// </para>
    /// <para>
    /// Applied here, in the serialisation boundary, not scattered through the domain: the engine's naming is not a
    /// contract, the response shape is.
    /// </para>
    /// </remarks>
    internal static string PlanetName(string enginePlanetName) => enginePlanetName.ToLowerInvariant();
}

/// <summary>One planet's Prastharashtakavarga: eight contributor rows of 0/1 per sign.</summary>
public sealed record KundaliPrastaraResponse(string Planet, IReadOnlyList<KundaliPrastaraRowResponse> Contributors);

/// <summary>One contributor row (lowercase contributor, UI enum).</summary>
public sealed record KundaliPrastaraRowResponse(string Contributor, IReadOnlyList<int> Bindus);

/// <summary>One planet's twelve sign-wise bindu counts plus its total - the UI's row shape.</summary>
public sealed record KundaliAshtakavargaBhinnaRow(string Planet, IReadOnlyList<int> Bindus, int Total);

/// <summary>Rule-set provenance for reading the bindu values.</summary>
public sealed record KundaliAshtakavargaLegendResponse(
    string Version,
    string Name,
    [property: System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    string? Note);

/// <summary>
/// KUN-15 comparison response. Mirrors the shared contract with no reshaping, so the UI receives exactly what the
/// business layer decided - in particular the scored/indeterminate discriminator, which a DTO rewrite could silently
/// flatten into a nullable number.
/// </summary>
/// <remarks>
/// There is no threshold, verdict or "match" field. That is a contract decision, not an omission: the owner has left
/// the minimum acceptable-match score open, so the API reports a score and declines to judge it.
/// </remarks>
public sealed record KundaliAshtakootaComparisonResponse(
    string PairKey,
    KundaliComparisonSideResponse ProfileA,
    KundaliComparisonSideResponse ProfileB,
    IReadOnlyList<KundaliAshtakootaCategoryResponse> Categories,
    double Total,
    int ScoredMaximum,
    int Maximum,
    string Certainty,
    KundaliManglikComparisonResponse Manglik,
    string RulesVersion,
    KundaliComparisonRolesResponse? Roles)
{
    public static KundaliAshtakootaComparisonResponse From(
        MyVedicStar.Kundali.Shared.KundaliAshtakootaComparison value) => new(
        value.PairKey,
        KundaliComparisonSideResponse.From(value.ProfileA),
        KundaliComparisonSideResponse.From(value.ProfileB),
        value.Categories.Select(KundaliAshtakootaCategoryResponse.From).ToArray(),
        value.Total,
        value.ScoredMaximum,
        value.Maximum,
        value.Certainty,
        KundaliManglikComparisonResponse.From(value.Manglik),
        value.RulesVersion,
        value.Roles is { } roles ? new KundaliComparisonRolesResponse(roles.Bride, roles.Groom) : null);
}

/// <summary>The roles the directional kootas were scored with.</summary>
public sealed record KundaliComparisonRolesResponse(Guid Bride, Guid Groom);

public sealed record KundaliComparisonSideResponse(Guid ProfileId, long Revision)
{
    public static KundaliComparisonSideResponse From(MyVedicStar.Kundali.Shared.KundaliComparisonSide value) =>
        new(value.ProfileId, value.Revision);
}

/// <summary>One koota. <c>Score</c> null means indeterminate and <c>Reason</c> then says why; both are never set.</summary>
public sealed record KundaliAshtakootaCategoryResponse(
    string Code,
    string Name,
    int Maximum,
    double? Score,
    string? Reason,
    string? Side,
    string Note)
{
    public static KundaliAshtakootaCategoryResponse From(
        MyVedicStar.Kundali.Shared.KundaliAshtakootaCategory value) =>
        new(value.Code, value.Name, value.Maximum, value.Score, value.Reason, value.Side, value.Note);
}

public sealed record KundaliManglikComparisonResponse(string StatusA, string StatusB, string Note)
{
    public static KundaliManglikComparisonResponse From(
        MyVedicStar.Kundali.Shared.KundaliManglikComparison value) =>
        new(value.StatusA, value.StatusB, value.Note);
}

public sealed record KundaliAshtakavargaTotalsResponse(
    IReadOnlyDictionary<string, int> PerPlanet,
    int GrandTotal)
{
    public static KundaliAshtakavargaTotalsResponse From(MyVedicStar.Kundali.Shared.KundaliAshtakavargaTotals value) =>
        new(value.PerPlanet.ToDictionary(pair => KundaliAshtakavargaResponse.PlanetName(pair.Key), pair => pair.Value,
            StringComparer.Ordinal), value.GrandTotal);
}


/// <summary>Time fields are omitted when the mode does not carry them, so no consumer can read a placeholder as a
/// real birth time.</summary>
public sealed record KundaliBirthDetailsResponse(
    string? Name,
    DateOnly BirthDate,
    string BirthTimeMode,
    [property: System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    string? BirthTime,
    [property: System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    string? WindowStart,
    [property: System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    string? WindowEnd,
    string PlaceName,
    decimal Latitude,
    decimal Longitude,
    string TimeZoneId)
{
    public static KundaliBirthDetailsResponse From(MyVedicStar.Kundali.Shared.KundaliBirthDetails value) => new(
        value.Name, value.BirthDate, value.BirthTimeMode.ToString().ToLowerInvariant(),
        FormatTime(value.BirthTime), FormatTime(value.BirthTimeFrom), FormatTime(value.BirthTimeTo),
        value.PlaceName, value.Latitude, value.Longitude, value.TimezoneId);

    /// <summary>
    /// api#322: the UI's birthDetailsSchema declares birthTime/windowStart/windowEnd as
    /// /^\d{2}:\d{2}$/ and optional — a TimeOnly serialises with seconds ("06:15:00") and a null, both of which
    /// fail safeParse. Emit HH:mm, and null when the value is withheld so the key is omitted.
    /// </summary>
    private static string? FormatTime(TimeOnly? value) =>
        value is null ? null : value.Value.ToString("HH:mm", System.Globalization.CultureInfo.InvariantCulture);
}

public sealed record KundaliConventionsResponse(
    string EphemerisProvider, string EphemerisVersion, string Ayanamsa, string HouseSystem, string NodeType,
    string Zodiac)
{
    public static KundaliConventionsResponse From(MyVedicStar.Kundali.Shared.KundaliOverviewConventions value) => new(
        value.EphemerisProvider, value.EphemerisVersion, value.Ayanamsa, value.HouseSystem, value.NodeType,
        value.Zodiac);
}

public sealed record KundaliAscendantResponse(string Sign, decimal DegreeWithinSign, string Nakshatra)
{
    public static KundaliAscendantResponse From(MyVedicStar.Kundali.Shared.KundaliAscendant value) =>
        new(value.Sign, value.DegreeWithinSign, value.Nakshatra);
}

public sealed record KundaliDashaResponse(string Lord, string Level, DateTimeOffset StartUtc, DateTimeOffset EndUtc)
{
    public static KundaliDashaResponse From(MyVedicStar.Kundali.Shared.KundaliDasha value) =>
        new(value.Lord, value.Level, value.StartUtc, value.EndUtc);
}

public sealed record KundaliPlacementResponse(string Graha, string Sign, int House, bool Retrograde)
{
    public static KundaliPlacementResponse From(MyVedicStar.Kundali.Shared.KundaliPlacement value) =>
        new(value.Graha, value.Sign, value.House, value.Retrograde);
}

/// <summary>A field that could not be produced, with a reason code the UI can distinguish from birth-time
/// uncertainty.</summary>
public sealed record KundaliUnsupportedResponse(string Path, string Reason)
{
    public static KundaliUnsupportedResponse From(MyVedicStar.Kundali.Shared.KundaliUnsupportedField value) =>
        new(value.Path, value.Reason);
}


/// <summary>KUN-12 Shadbala and Bhava Bala. Two separate top-level objects by contract: planetary strength and house
/// strength are different quantities and merging them into one score would produce a meaningless number.</summary>
/// <param name="Complete">False while any classical component is missing. A consumer must check this before comparing
/// <c>ratioToThreshold</c> to the classical required-rupas table.</param>
public sealed record KundaliBalaResponse(
    string RulesVersion,
    string Unit,
    bool Complete,
    IReadOnlyList<KundaliShadbalaPlanetResponse> Shadbala,
    IReadOnlyList<KundaliBhavaBalaHouseResponse> BhavaBala,
    IReadOnlyList<KundaliUnsupportedResponse> Unsupported)
{
    public static KundaliBalaResponse From(MyVedicStar.Kundali.Shared.KundaliBalaSection value) => new(
        value.RulesVersion,
        value.Unit,
        value.Complete,
        value.Shadbala.Select(KundaliShadbalaPlanetResponse.From).ToArray(),
        value.BhavaBala.Select(KundaliBhavaBalaHouseResponse.From).ToArray(),
        value.Unsupported.Select(KundaliUnsupportedResponse.From).ToArray());
}

/// <summary>One planet's strength. <c>componentsWithheld</c> names the classical components that are missing, so a
/// partial total is never mistaken for a six-fold score.</summary>
/// <remarks><b><c>components</c> cannot be summed, or ranked, as strength; <c>total</c> is the strength.</b> The
/// dictionary discloses the parts of <c>total</c> so a client can audit it, not a set of numbers to add up:
/// <c>total</c> sums exactly the members of <c>componentsInTotal</c> and excludes <c>componentsExcludedFromTotal</c>.
/// <para>A client summing <c>components</c> is wrong twice over, and silently. A withheld component (see
/// <c>componentsWithheld</c>) is a key that is simply absent, so the sum drops an unknown quantity without changing
/// shape. A placeholder component is present with a real-looking number (<c>dig</c> is <c>0.0</c>), so the sum adds a
/// zero that was never strength and is numerically identical to a measured zero.</para>
/// <para><c>componentStates</c> is total over <c>components</c> - one state per key - and is the only discriminator
/// between a measured value and a placeholder. Read <c>total</c> for strength, and gate any comparison of
/// <c>ratioToThreshold</c> on the section's <c>complete</c> flag.</para></remarks>
public sealed record KundaliShadbalaPlanetResponse(
    string Planet,
    IReadOnlyDictionary<string, double> Components,
    IReadOnlyDictionary<string, string> ComponentStates,
    double Total,
    double? RequiredRupas,
    double? RatioToThreshold,
    IReadOnlyList<string> ComponentsWithheld,
    IReadOnlyList<string> ComponentsInTotal,
    IReadOnlyList<string> ComponentsExcludedFromTotal)
{
    /// <remarks>Component names are emitted in the UI contract's wire vocabulary - lower case (<c>sthana</c>,
    /// <c>dig</c>, ...; <c>shadbalaComponentValues</c> in <c>kundali-bala.ts</c>). The UI judges completeness by
    /// comparing <c>componentsInTotal</c> with that closed set, so the engine's PascalCase names would make a complete
    /// total read as partial (and a <c>complete: true</c> section fail the schema).</remarks>
    public static KundaliShadbalaPlanetResponse From(
        MyVedicStar.Kundali.Shared.KundaliShadbalaPlanet value) => new(
        value.Planet,
        WireKeys(value.Components),
        WireKeys(value.ComponentStates),
        value.Total,
        value.RequiredRupas,
        value.RatioToThreshold,
        WireNames(value.ComponentsWithheld),
        WireNames(value.ComponentsInTotal),
        WireNames(value.ComponentsExcludedFromTotal))
    {
        ComponentParts = value.ComponentParts.ToDictionary(pair => WireName(pair.Key),
            pair => (IReadOnlyList<KundaliShadbalaSubPartResponse>)pair.Value
                .Select(part => new KundaliShadbalaSubPartResponse(WireName(part.Name), part.Virupas)).ToArray(),
            StringComparer.Ordinal),
        IshtaPhala = value.IshtaPhala,
        KashtaPhala = value.KashtaPhala,
        Rank = value.Rank,
    };

    /// <summary>Sub-parts per component (wire names, lower case), in virupas: how each component was built. Never
    /// summed as strength. Kala includes <c>yuddha</c> (0 when the planet is not at war); Drik lists each aspecting
    /// planet with a signed value.</summary>
    public IReadOnlyDictionary<string, IReadOnlyList<KundaliShadbalaSubPartResponse>> ComponentParts { get; init; } =
        new Dictionary<string, IReadOnlyList<KundaliShadbalaSubPartResponse>>(StringComparer.Ordinal);

    /// <summary>Ishta Phala, virupas 0-60 (BPHS ch. 28: sqrt(Uchcha x Chesta)). Absent when Chesta is withheld.</summary>
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public double? IshtaPhala { get; init; }

    /// <summary>Kashta Phala, virupas 0-60 (sqrt((60 - Uchcha) x (60 - Chesta))). Absent when Chesta is withheld.</summary>
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public double? KashtaPhala { get; init; }

    /// <summary>Relative rank by ratio to required rupas, 1 = strongest. Absent unless every total is complete.</summary>
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public int? Rank { get; init; }

    /// <summary>The wire spelling of a component name.</summary>
    internal static string WireName(string component) => component.ToLowerInvariant();

    internal static IReadOnlyDictionary<string, T> WireKeys<T>(IReadOnlyDictionary<string, T> values) =>
        values.ToDictionary(pair => WireName(pair.Key), pair => pair.Value, StringComparer.Ordinal);

    private static IReadOnlyList<string> WireNames(IReadOnlyList<string> names) => names.Select(WireName).ToArray();
}

/// <summary>One house's strength, with its own component breakdown.</summary>
public sealed record KundaliBhavaBalaHouseResponse(
    int House,
    IReadOnlyDictionary<string, double> Components,
    double Total)
{
    public static KundaliBhavaBalaHouseResponse From(
        MyVedicStar.Kundali.Shared.KundaliBhavaBalaHouse value) => new(
        value.House,
        KundaliShadbalaPlanetResponse.WireKeys(value.Components),
        value.Total)
    {
        Rank = value.Rank
    };

    /// <summary>1 = strongest house by total. Absent unless all twelve houses are computed.</summary>
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public int? Rank { get; init; }
}

/// <summary>One Shadbala sub-part: wire name (lower case) and value in virupas.</summary>
public sealed record KundaliShadbalaSubPartResponse(string Name, double Virupas);

/// <summary>
/// KUN-13 transit response. Every number is accompanied by the instant it describes, the instant it was computed and
/// the instant it expires, so a client never has to guess freshness.
/// </summary>
public sealed record KundaliTransitsSectionResponse(
    DateTimeOffset ReferenceInstant,
    string Timezone,
    DateTimeOffset ComputedAt,
    DateTimeOffset ExpiresAt,
    KundaliTransitGrahaResponse? Saturn,
    KundaliTransitGrahaResponse? Jupiter,
    KundaliSadeSatiResponse? SadeSati,
    IReadOnlyList<KundaliDatedTransitResponse> DatedTransits,
    IReadOnlyList<KundaliUnsupportedResponse> Unsupported)
{
    public static KundaliTransitsSectionResponse From(MyVedicStar.Kundali.Shared.KundaliTransitsSection value) => new(
        value.ReferenceInstant,
        value.Timezone,
        value.ComputedAt,
        value.ExpiresAt,
        value.Saturn is null ? null : KundaliTransitGrahaResponse.From(value.Saturn),
        value.Jupiter is null ? null : KundaliTransitGrahaResponse.From(value.Jupiter),
        value.SadeSati is null ? null : KundaliSadeSatiResponse.From(value.SadeSati),
        value.DatedTransit.Select(KundaliDatedTransitResponse.From).ToArray(),
        value.Unsupported.Select(KundaliUnsupportedResponse.From).ToArray());
}

public sealed record KundaliTransitGrahaResponse(
    string Graha,
    string Sign,
    double? Longitude,
    bool? IsRetrograde,
    IReadOnlyList<KundaliTransitWindowResponse> Windows)
{
    public static KundaliTransitGrahaResponse From(MyVedicStar.Kundali.Shared.KundaliTransitGraha value) => new(
        value.Graha, value.Sign, value.Longitude, value.IsRetrograde,
        value.Windows.Select(KundaliTransitWindowResponse.From).ToArray());
}

/// <summary>Start inclusive, end exclusive: a boundary instant belongs to exactly one window.</summary>
public sealed record KundaliTransitWindowResponse(string Sign, DateTimeOffset StartUtc, DateTimeOffset EndUtc)
{
    public static KundaliTransitWindowResponse From(MyVedicStar.Kundali.Shared.KundaliTransitWindow value) =>
        new(value.Sign, value.StartUtc, value.EndUtc);
}

public sealed record KundaliSadeSatiResponse(
    string Phase,
    bool Active,
    string MoonSign,
    DateTimeOffset StartUtc,
    DateTimeOffset EndUtc,
    bool IsPartial,
    IReadOnlyList<KundaliSadeSatiPhaseResponse> Phases)
{
    public static KundaliSadeSatiResponse From(MyVedicStar.Kundali.Shared.KundaliSadeSati value) => new(
        value.Phase, value.Active, value.MoonSign, value.StartUtc, value.EndUtc, value.IsPartial,
        value.Phases.Select(KundaliSadeSatiPhaseResponse.From).ToArray());
}

public sealed record KundaliSadeSatiPhaseResponse(string Phase, string Sign, DateTimeOffset StartUtc,
    DateTimeOffset EndUtc)
{
    public static KundaliSadeSatiPhaseResponse From(MyVedicStar.Kundali.Shared.KundaliSadeSatiPhase value) =>
        new(value.Phase, value.Sign, value.StartUtc, value.EndUtc);
}

public sealed record KundaliDatedTransitResponse(string Graha, string EventType, string Sign, DateTimeOffset AtUtc)
{
    public static KundaliDatedTransitResponse From(MyVedicStar.Kundali.Shared.KundaliDatedTransit value) =>
        new(value.Graha, value.EventType, value.Sign, value.AtUtc);
}

/// <summary>
/// One alert consent as returned. <c>Channel</c> is present because a client must be able to show which channel it
/// consented to, and the server validates it rather than trusting the request.
/// </summary>
public sealed record KundaliAlertPreferenceResponse(
    string EventType,
    string Channel,
    DateTimeOffset ConsentedAtUtc,
    DateTimeOffset UpdatedAtUtc)
{
    public static KundaliAlertPreferenceResponse From(MyVedicStar.Kundali.Shared.KundaliAlertPreference value) =>
        new(value.EventType, value.Channel, value.ConsentedAtUtc, value.UpdatedAtUtc);
}

/// <summary>KUN-13 alert subscription request. <c>EventTypes</c> is required; an empty list is a 400, not a no-op.</summary>
public sealed record KundaliAlertSubscriptionRequest(IReadOnlyList<string> EventTypes, string Channel);

/// <summary>The full consent state for a profile, shaped for the UI contract (api#322).</summary>
/// <remarks>
/// <para>
/// The UI validates this payload against <c>kundaliAlertsSchema</c> (<c>kundali-transits.ts</c>), which is
/// <c>{ subscriptions: [{ eventTypes: string[], channel }] }</c> - grouped per channel, with field name
/// <c>eventTypes</c> (plural). The API had been sending one row per consent (<c>eventType</c>, plus the consent
/// timestamps), so every GET/PUT 200 failed safeParse exactly as yogas/ashtakavarga/varshaphal did.
/// </para>
/// <para>
/// Nothing is dropped by the grouping: the same consents are represented, per channel. <c>supportedEventTypes</c>
/// and <c>supportedChannels</c> are no longer on the wire because the schema does not declare them and zod would
/// strip them anyway.
/// </para>
/// </remarks>
public sealed record KundaliAlertsResponse(IReadOnlyList<KundaliAlertSubscriptionResponse> Subscriptions)
{
    public static KundaliAlertsResponse From(IReadOnlyList<MyVedicStar.Kundali.Shared.KundaliAlertPreference> values) =>
        new(values
            .GroupBy(value => value.Channel, StringComparer.Ordinal)
            .Select(channel => new KundaliAlertSubscriptionResponse(
                channel.Select(value => value.EventType).ToArray(), channel.Key))
            .ToArray());
}

/// <summary>One channel and the event types consented on it, matching the UI's subscription object.</summary>
public sealed record KundaliAlertSubscriptionResponse(IReadOnlyList<string> EventTypes, string Channel);

/// <summary>KUN-10 yoga and dosha section, shaped for the UI contract (api#308).</summary>
/// <remarks>
/// <para>
/// The UI validates this payload against <c>kundali-yogas.ts</c> before rendering and refuses to render on failure.
/// The previous shape (rulesVersion / evaluated / notEvaluated / unsupported) failed that validation on every 200
/// response, which is what "yogas fail to load" was. The shape below is the UI schema's, field for field.
/// </para>
/// <para>
/// The engine still separates evaluated from never-evaluated; that distinction is carried by each assessment's
/// <c>status</c> (<c>indeterminate</c>), which the schema uses to distinguish them - not by array membership.
/// </para>
/// </remarks>
public sealed record KundaliYogasResponse(
    string Availability,
    [property: System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    string? Reason,
    IReadOnlyList<KundaliYogaAssessmentResponse> Assessments,
    IReadOnlyList<KundaliYogaFamilyResponse> Families,
    IReadOnlyList<string> RuleSetVersions)
{
    public static KundaliYogasResponse From(MyVedicStar.Kundali.Shared.KundaliYogasSection value)
    {
        // An assessment the Rule Engine decided carries the knowledge release as its rule-set version; Star's own keep
        // Star's catalogue version, so a mixed payload states which rule set decided each row.
        var assessments = value.Evaluated.Concat(value.NotEvaluated)
            .Select(a => KundaliYogaAssessmentResponse.From(a,
                a.Source?.Release ?? value.RulesVersion))
            .ToArray();

        // api#311: a section with unsupported entries AND no assessments is one the engine could not build. Emitting
        // "computed" here is the "empty array alone" shape the schema comment calls a day-one bug - the consumer
        // cannot tell it from a chart where no yoga applies. The reason names the cause; it is mapped onto the UI's
        // closed enum rather than passed through, because an unknown string fails safeParse.
        var unavailable = value.Evaluated.Count == 0 && value.NotEvaluated.Count == 0
            && value.Unsupported.Count > 0;
        var availability = unavailable ? "unsupported" : "computed";
        var reason = unavailable ? AvailabilityReason.From(value.Unsupported[0].Reason) : null;

        return new KundaliYogasResponse(
            availability,
            reason,
            assessments,
            KundaliYogaFamilyResponse.From(value),
            value.KnowledgeRelease is { } release ? [value.RulesVersion, release] : [value.RulesVersion]);
    }
}

/// <summary>One assessed combination, in the UI's shape.</summary>
public sealed record KundaliYogaAssessmentResponse(
    string Key,
    string Family,
    string Code,
    string Name,
    string Scope,
    string Status,
    IReadOnlyList<KundaliYogaConditionResponse> Conditions,
    IReadOnlyList<KundaliYogaFactorResponse> Supporting,
    IReadOnlyList<KundaliYogaFactorResponse> Opposing,
    IReadOnlyList<KundaliYogaFactorResponse> Exceptions,
    IReadOnlyList<KundaliYogaFactorResponse> Cancellations,
    string RuleSetVersion,
    IReadOnlyList<string> Families,
    [property: System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    KundaliYogaSourceResponse? Source = null)
{
    public static KundaliYogaAssessmentResponse From(
        MyVedicStar.Kundali.Shared.KundaliYogaAssessment value, string ruleSetVersion) => new(
        value.Code,
        FamilyOf(value.Code),
        value.Code,
        value.Name,
        value.Scope,
        value.Status,
        ConditionsOf(value),
        value.Supporting.Select(KundaliYogaFactorResponse.From).ToArray(),
        value.Opposing.Select(KundaliYogaFactorResponse.From).ToArray(),
        value.Exceptions.Select(KundaliYogaFactorResponse.From).ToArray(),
        value.Cancellations.Select(KundaliYogaFactorResponse.From).ToArray(),
        ruleSetVersion,
        FamiliesOf(value.Code),
        KundaliYogaSourceResponse.From(value.Source));

    /// <summary>
    /// The conditions to serialise. For an <c>indeterminate</c> assessment the engine reports no
    /// <c>Conditions</c> but does report <c>UntestedComponents</c> - the inputs it could not use. The UI schema
    /// requires at least one <c>truth:"unknown"</c> condition on an indeterminate verdict ("the user would see
    /// 'cannot decide' with nothing to expand and no way to learn why", kundali-yogas.ts), so each untested
    /// component becomes one unknown condition carrying the engine's own wording.
    /// </summary>
    /// <remarks>
    /// Nothing is invented: the text is <c>UntestedComponents</c> verbatim. An indeterminate assessment with no
    /// untested component cannot be explained honestly, and is refused rather than given filler - the schema would
    /// reject it anyway, and failing here names the rule that broke.
    /// </remarks>
    private static IReadOnlyList<KundaliYogaConditionResponse> ConditionsOf(
        MyVedicStar.Kundali.Shared.KundaliYogaAssessment value)
    {
        var conditions = value.Conditions.Select(KundaliYogaConditionResponse.From).ToList();

        if (value.Status == "indeterminate" && conditions.All(c => c.Truth != "unknown"))
        {
            if (value.UntestedComponents.Count == 0)
                throw new InvalidOperationException(
                    $"yoga '{value.Code}' is indeterminate but reports no untested component, so the reason it " +
                    "could not be decided cannot be stated. The explanation must come from the engine, not filler.");

            foreach (var component in value.UntestedComponents)
                conditions.Add(new KundaliYogaConditionResponse(component, component, "unknown"));
        }

        return conditions;
    }

    /// <summary>
    /// The single <c>family</c> field: the first (primary) family of <see cref="FamiliesOf"/>, so a yoga is never
    /// labelled a family the classical references do not support.
    /// </summary>
    /// <remarks>
    /// api#325 (owner decision on api#310): ui#181 widened the UI enum with <c>arishta</c> and <c>graha-samyoga</c>
    /// (ui main <c>e1696b3</c>), so all three corrected classifications are sent as the single family as well -
    /// <c>kemadruma</c> -&gt; <c>arishta</c>, <c>chandra-mangala</c> -&gt; <c>dhana</c>, <c>budha-aditya</c> -&gt;
    /// <c>graha-samyoga</c>. The earlier raja fallback is deleted; the classical basis is in
    /// <c>docs/kundali/yoga-family-classification.md</c>.
    /// </remarks>
    internal static string FamilyOf(string code) => FamiliesOf(code)[0];

    /// <summary>
    /// Every family a code belongs to. Additive alongside the single <c>family</c>: a yoga may carry more than one
    /// family where the classical references justify it, and this list is never truncated to one member.
    /// </summary>
    /// <remarks>
    /// api#325: the three corrected codes carry their corrected family here (<c>arishta</c>, <c>dhana</c>,
    /// <c>graha-samyoga</c>) instead of the raja inflation they had before. The classical basis for each mapping is
    /// recorded in <c>docs/kundali/yoga-family-classification.md</c>; a yoga may carry more than one family, so this
    /// returns a list and is never truncated to one member.
    /// </remarks>
    internal static IReadOnlyList<string> FamiliesOf(string code) => code switch
    {
        "gaja-kesari" => ["gaja-kesari"],
        "manglik" => ["manglik"],
        "kaal-sarp" => ["kaal-sarp"],
        "kemadruma" => ["arishta"],
        "chandra-mangala" => ["dhana"],
        "budha-aditya" => ["graha-samyoga"],
        // Rule Engine yogas (MVS-KB-0001). The five Mahapurusha yogas are their own family. The four lunar yogas of
        // Brihat Jataka ch. 13 have no family of their own in the UI enum yet; they are filed by the results the text
        // gives them (docs/kundali/yoga-family-classification.md).
        "hamsa" or "malavya" or "ruchaka" or "bhadra" or "sasa" => ["panch-mahapurusha"],
        "sunapha" or "anapha" or "durudhara" => ["dhana"],
        "adhi" => ["raja"],
        _ => throw new InvalidOperationException($"yoga code '{code}' has no family mapping"),
    };

    /// <summary>
    /// Whether a code has a family member at all (api#310): the family enum is closed and the combination codes are
    /// not yoga families, so callers that enumerate owned families ask this rather than treating a throw as a signal
    /// about the whole catalogue.
    /// </summary>
    internal static bool HasFamily(string code) => code is "gaja-kesari" or "manglik" or "kaal-sarp"
        or "kemadruma" or "chandra-mangala" or "budha-aditya" or "hamsa" or "malavya" or "ruchaka" or "bhadra"
        or "sasa" or "sunapha" or "anapha" or "durudhara" or "adhi";
}

/// <summary>Coverage per owned family: which the payload can speak to, and why not when it cannot.</summary>
public sealed record KundaliYogaFamilyResponse(
    string Family,
    bool Available,
    [property: System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    string? Reason)
{
    /// <summary>
    /// api#317: the families this payload emits, derived from the published rule catalogue rather than a hand-kept
    /// list. A family is owned only when the catalogue has at least one code that maps to it, so a family with no
    /// rule cannot appear available by accident - and a code added to the catalogue with no family mapping throws
    /// here, on the coverage path itself, instead of silently vanishing from the list.
    /// </summary>
    /// <remarks>
    /// The catalogue is read from <c>KundaliYogaCatalogue.Codes</c> (Shared) because the API layer cannot reference
    /// the engine project directly; a calculation-side test asserts the two lists agree, so a rule code added in
    /// the engine cannot drift from the coverage list without a red test.
    /// </remarks>
    internal static IReadOnlyList<string> OwnedFamilies() =>
        MyVedicStar.Kundali.Shared.KundaliYogaCatalogue.Codes
            .Select(KundaliYogaAssessmentResponse.FamilyOf)
            .Distinct(StringComparer.Ordinal)
            .OrderBy(f => f, StringComparer.Ordinal)
            .ToArray();
    public static IReadOnlyList<KundaliYogaFamilyResponse> From(
        MyVedicStar.Kundali.Shared.KundaliYogasSection value)
    {
        // Families of the Rule Engine's yogas are owned only when the engine actually answered for this chart.
        var families = OwnedFamilies()
            .Union(value.Evaluated.Concat(value.NotEvaluated).Select(a => KundaliYogaAssessmentResponse.FamilyOf(a.Code)),
                StringComparer.Ordinal)
            .OrderBy(f => f, StringComparer.Ordinal)
            .ToArray();

        // api#325: the coverage rows are the enum-compatible family names this payload can emit (FamilyOf), the same
        // names the assessments carry in their `family` field. An unmapped code still throws, so a catalogue code
        // without a mapping cannot silently vanish from the coverage list.
        var evaluatedFamilies = value.Evaluated.Concat(value.NotEvaluated)
            .Select(a => KundaliYogaAssessmentResponse.FamilyOf(a.Code))
            .ToHashSet(StringComparer.Ordinal);

        return families
            .Select(f => evaluatedFamilies.Contains(f)
                ? new KundaliYogaFamilyResponse(f, true, null)
                : new KundaliYogaFamilyResponse(f, false, "rule-not-implemented"))
            .ToArray();
    }
}

/// <summary>
/// Where an assessment's verdict came from (additive; older clients ignore it). <c>kind</c> is <c>rule-engine</c> or
/// <c>star</c>; <c>basis</c> is <c>classical</c>, <c>modern</c> (a modern definition, not from the classical texts) or
/// <c>calculation</c> (Star's own rules). <c>interpretation</c> is the plain-language text of the release's approved
/// template (present rules only), <c>reason</c> says why a rule could not be decided, and <c>citations</c> name the
/// book and chapter/verse.
/// </summary>
public sealed record KundaliYogaSourceResponse(
    string Kind,
    string Basis,
    [property: System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    string? Release,
    [property: System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    string? RuleId,
    [property: System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    string? Interpretation,
    [property: System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    string? Reason,
    IReadOnlyList<KundaliYogaCitationResponse> Citations)
{
    public static KundaliYogaSourceResponse? From(MyVedicStar.Kundali.Shared.KundaliYogaSource? value) =>
        value is null
            ? null
            : new(value.Kind, value.Basis, value.Release, value.RuleId, value.Interpretation, value.Reason,
                value.Citations.Select(c => new KundaliYogaCitationResponse(c.Title, c.Locator)).ToArray());
}

/// <summary>One cited text: title, and the chapter/verse/page locator when the release records one.</summary>
public sealed record KundaliYogaCitationResponse(
    string Title,
    [property: System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    string? Locator);

/// <summary>A supporting/opposing/exception/cancellation factor: stable code plus rule-set text.</summary>
public sealed record KundaliYogaFactorResponse(string Code, string Text)
{
    public static KundaliYogaFactorResponse From(string text) => new(text, text);
}

/// <summary>One condition, with the fact it was tested against.</summary>
public sealed record KundaliYogaConditionResponse(string Code, string Text, string Truth)
{
    public static KundaliYogaConditionResponse From(MyVedicStar.Kundali.Shared.KundaliYogaCondition value) =>
        new(value.Text, value.Text, value.Truth ? "true" : "false");
}

/// <summary>KUN-17 report request as it arrives. `Sections` is validated against the published closed set, so an
/// unknown id is a 400 rather than something silently dropped.</summary>
public sealed record KundaliReportRequestResponse(
    string Variant,
    string[] Sections,
    string? Locale)
{
    public MyVedicStar.Kundali.Shared.KundaliReportRequest ToRequest() =>
        new(Variant, Sections ?? [], Locale);
}

/// <summary>KUN-17 report state. `DownloadUrl` is owner-scoped and `DownloadExpiresAtUtc` is the EFFECTIVE expiry -
/// the minimum of the issue window and the report's own lifetime - so a client that checks the field and a server
/// that enforces validity agree by construction.</summary>
/// <remarks>`DownloadUrl` is this API's own authenticated download route (with the lease expiry in its query), never a
/// storage URL: the stored document reference is internal and is not published. Both download fields are null until
/// the report is ready.</remarks>
public sealed record KundaliReportResponse(
    Guid ReportId,
    Guid ProfileId,
    string Variant,
    string[] Sections,
    string Status,
    long Revision,
    DateTimeOffset RequestedAtUtc,
    DateTimeOffset? CompletedAtUtc,
    string? DownloadUrl,
    DateTimeOffset? DownloadExpiresAtUtc,
    KundaliReportFailureResponse[] Failures)
{
    /// <summary>Maps a report. <paramref name="downloadLink"/> builds the API download URL for a ready report with a
    /// lease; without it (or without a lease) no download URL is published. The internal document reference in
    /// <c>value.DownloadUrl</c> is never copied to the response.</summary>
    public static KundaliReportResponse From(MyVedicStar.Kundali.Shared.KundaliReport value,
        Func<MyVedicStar.Kundali.Shared.KundaliReport, string?>? downloadLink = null)
    {
        var link = value is { Status: MyVedicStar.Kundali.Shared.KundaliReportStatus.Ready, DownloadUrl: not null,
                DownloadExpiresAtUtc: not null } && downloadLink is not null
            ? downloadLink(value)
            : null;
        return new(value.ReportId, value.ProfileId, value.Variant, value.Sections.ToArray(), value.Status,
            value.Revision, value.RequestedAtUtc, value.CompletedAtUtc, link, link is null ? null : value.DownloadExpiresAtUtc,
            value.Failures.Select(KundaliReportFailureResponse.From).ToArray());
    }
}

/// <summary>Where a generation failure happened and what happened. `Code` is from the closed
/// `KundaliReportFailureCodes` set so a client can translate it; `Detail` is diagnostic text that is never
/// rendered to a user.</summary>
public sealed record KundaliReportFailureResponse(string Section, string Code, string? Detail)
{
    public static KundaliReportFailureResponse From(MyVedicStar.Kundali.Shared.KundaliReportFailure value) =>
        new(value.Section, value.Code, value.Detail);
}

/// <summary>KUN-16 remedies (api#128). Every item is bound to the finding it addresses, with that finding's status.
/// Only <c>evaluated</c> findings are ever emitted with a remedy; suppressed findings appear in <c>unsupported</c>
/// with a reason code, so an omission is attributable rather than silent.</summary>
public sealed record KundaliRemediesResponse(
    string CatalogVersion,
    IReadOnlyList<KundaliRemedyResponse> Items,
    IReadOnlyList<KundaliUnsupportedResponse> Unsupported)
{
    public static KundaliRemediesResponse From(MyVedicStar.Kundali.Shared.KundaliRemediesSection value) => new(
        value.CatalogVersion,
        value.Items.Select(KundaliRemedyResponse.From).ToArray(),
        value.Unsupported.Select(KundaliUnsupportedResponse.From).ToArray());
}

/// <summary>One remedy. <paramref name="FindingStatus"/> is the status the remedy was emitted under.</summary>
public sealed record KundaliRemedyResponse(
    string FindingCode,
    string FindingStatus,
    string Category,
    string Suggestion,
    string Tradition,
    string Reference)
{
    public static KundaliRemedyResponse From(MyVedicStar.Kundali.Shared.KundaliRemedy value) => new(
        value.FindingCode, value.FindingStatus, value.Category, value.Suggestion, value.Tradition, value.Reference);
}
