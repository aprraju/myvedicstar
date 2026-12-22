namespace MyVedicStar.Kundali.Shared;

/// <summary>
/// The engine's published capability boundary (ADR-0016 section 3). This is authoritative data, not a comment:
/// the engine, Business layer, API and UI all read it, and a regression test asserts it verbatim, so removing or
/// editing an entry requires an ADR change. Callers must never interpret an absent capability as "supported but
/// empty"; absent means unsupported, and every unsupported capability is named here with its reason.
/// </summary>
public static class KundaliCapabilities
{
    /// <summary>Divisionals produced as definitive facts. D9 (Navamsa) is the smallest supported division; every
    /// supported divisional has a cut wide enough to absorb the Lagna accuracy budget in ADR-0016 section 4.</summary>
    public static readonly IReadOnlyList<int> SupportedDivisionalCharts = [1, 2, 3, 4, 7, 9, 10, 12, 16, 20, 24, 27, 30, 40, 45];

    /// <summary>Divisionals returned only provisional (with a boundary distance), never as definitive facts. D60
    /// (Shashtiamsa) is a half-degree cut and additionally needs an arc-second Lagna, which this provider set does
    /// not reach. Its graha placements are computed by the BPHS 6.33 rule and served with precision "provisional"
    /// (wire: "approximate", reason "provisional-divisional"); its Lagna sign is not published.</summary>
    public static readonly IReadOnlyList<int> ProvisionalDivisionalCharts = [60];

    /// <summary>Shadbala components that are computed: all six classical components (BPHS ch. 27). Chesta Bala uses
    /// the classical Seeghra-kendra (mean against true longitude), not a velocity series.</summary>
    public static readonly IReadOnlyList<string> SupportedShadbalaComponents =
        ["Sthana", "Dig", "Kala", "Chesta", "Naisargika", "Drik"];

    /// <summary>No component is unsupported by the build. What a particular chart cannot support (no published
    /// ascendant, an inexact birth time, a planetary war) is reported per chart by the Bala section itself.</summary>
    public static readonly IReadOnlyList<string> UnsupportedShadbalaComponents = [];

    /// <summary>Inclusive supported birth-date range. Instants outside it are refused, not extrapolated.</summary>
    public static readonly DateOnly MinimumSupportedBirthDate = new(1800, 1, 1);
    public static readonly DateOnly MaximumSupportedBirthDate = new(2050, 12, 31);

    /// <summary>Rahu/Ketu are the mean lunar node. True-node positions are not produced.</summary>
    public const string LunarNodeConvention = "MeanNode";

    /// <summary>Latitude convention for the ascendant: true sidereal (no refraction, no topocentric parallax).</summary>
    public const string AscendantConvention = "GeocentricTrueSidereal";

    /// <summary>KUN-15 comparison capabilities. Declared as data rather than inferred from the presence of the
    /// comparison endpoint, because a client may only claim what the boundary says: the UI gates its comparison surface
    /// on this flag, so leaving it out would make the endpoint unusable through no fault of the endpoint.
    /// <see cref="AshtakootaComparisonIndeterminateReasons"/> is published for the same reason as the unsupported lists
    /// above - a caller renders "unavailable, and why" from the report instead of hard-coding reason strings.</summary>
    public const bool PublishesAshtakootaComparison = true;

    /// <summary>Machine-readable reasons a category can be indeterminate (see
    /// <see cref="KundaliAshtakootaCategory.Reason"/>). Published so a client can map each reason to localized copy
    /// without guessing at server vocabulary.</summary>
    public static readonly IReadOnlyList<string> AshtakootaComparisonIndeterminateReasons =
        ["birth-time-uncertainty", "missing-placement", "unsupported-input"];

    public static bool IsSupportedDivisional(int divisions) => SupportedDivisionalCharts.Contains(divisions);
    public static bool IsProvisionalDivisional(int divisions) => ProvisionalDivisionalCharts.Contains(divisions);

    /// <summary>
    /// The UI schema's closed divisional-chart enum, as wire strings (api#323).
    /// </summary>
    /// <remarks>
    /// Mirrors <c>divisionalChartValues</c> in the UI contract. It is one list here, not a mapping scattered over the
    /// serialiser, so the facade can refuse a division the UI could not name BEFORE a response record is built.
    /// `BhavaChalit` is in the schema but has no numeric division, so it is not reachable from the int the API takes.
    /// </remarks>
    public static readonly IReadOnlyList<string> WireDivisionalCharts =
        ["D1", "D2", "D3", "D4", "D7", "D9", "D10", "D12", "D16", "D20", "D24", "D27", "D30", "D40", "D45", "D60",
            "BhavaChalit"];

    /// <summary>The sixteen vargas of BPHS ch. 6 (Shodashavarga), in the order the text lists them: the set the
    /// vargas section returns. Every one is supported or provisional above.</summary>
    public static readonly IReadOnlyList<int> ShodashvargaCharts = [1, 2, 3, 4, 7, 9, 10, 12, 16, 20, 24, 27, 30, 40, 45, 60];

    /// <summary>
    /// Whether a divisional NUMBER has a name in the UI schema's enum. A division the schema cannot label must be
    /// refused, not served with a guess.
    /// </summary>
    public static bool IsNamedDivisional(int divisions) => WireDivisionalCharts.Contains("D" + divisions);

    public static bool IsSupportedBirthDate(DateOnly dateOfBirth) =>
        dateOfBirth >= MinimumSupportedBirthDate && dateOfBirth <= MaximumSupportedBirthDate;

    /// <summary>The published boundary as returned by the API, so a client never has to hard-code it.</summary>
    public static KundaliCapabilityReport Report() => new(
        SupportedDivisionalCharts,
        ProvisionalDivisionalCharts,
        SupportedShadbalaComponents,
        UnsupportedShadbalaComponents,
        LunarNodeConvention,
        AscendantConvention,
        MinimumSupportedBirthDate,
        MaximumSupportedBirthDate,
        PublishesAshtakootaComparison,
        AshtakootaComparisonIndeterminateReasons,
        [
            "D60 is placed by the BPHS Shashtiamsa rule but returned provisional only (approximate, without a Lagna marker); divisionals finer than D9 are never asserted as definitive.",
            "Shadbala Yuddha Bala (planetary war) is not computed: the victor needs planetary latitudes, so when two of Mars-Saturn are within one degree both totals are reported partial.",
            "Tight Nakshatra and pada boundaries are not asserted; a placement inside the accuracy budget is marked provisional.",
            "Rahu/Ketu use the mean lunar node; true-node positions are not produced.",
            "No arc-second astronomy, eclipse prediction, topocentric parallax or atmospheric refraction.",
            "Birth dates outside the supported range are refused rather than extrapolated."
        ],
        // The report section set is the same closed vocabulary the module uses for persistence, so a client cannot
        // ask for a section the server does not define, and the two lists cannot drift apart.
        KundaliSections.All);
}

/// <summary>Immutable capability payload. Serialised as data so the UI can render "not supported, and why".</summary>
public sealed record KundaliCapabilityReport(
    IReadOnlyList<int> SupportedDivisionalCharts,
    IReadOnlyList<int> ProvisionalDivisionalCharts,
    IReadOnlyList<string> SupportedShadbalaComponents,
    IReadOnlyList<string> UnsupportedShadbalaComponents,
    string LunarNodeConvention,
    string AscendantConvention,
    DateOnly MinimumSupportedBirthDate,
    DateOnly MaximumSupportedBirthDate,
    /// <summary>True when the KUN-15 two-profile Ashtakoota comparison is served. Published as a flag so a client that
    /// gates on capabilities can enable the surface from the boundary alone.</summary>
    bool SupportsAshtakootaComparison,
    /// <summary>The closed set of reasons an Ashtakoota category can be indeterminate.</summary>
    IReadOnlyList<string> AshtakootaComparisonIndeterminateReasons,
    IReadOnlyList<string> UnsupportedCapabilities,
    /// <summary>The closed set of section ids a report can be asked for. Published so a client binds to these ids
    /// instead of asserting the server's structure; a report request naming anything outside this set is rejected
    /// rather than silently ignored.</summary>
    IReadOnlyList<string> ReportSections);
