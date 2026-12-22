namespace MyVedicStar.Kundali.Calculation;

/// <summary>
/// Reason codes for values the engine cannot return. Deliberately capability-specific rather than a single generic
/// code, because the three states mean genuinely different things to a caller and to whoever fixes them next.
/// </summary>
public static class KundaliCalculationReasons
{
    /// <summary>The birth time is not exact, so this time-dependent value is indeterminate. Not a gap in the
    /// engine - a fact about the input.</summary>
    public const string RequiresExactBirthTime = "requires-exact-birth-time";

    /// <summary>The engine can compute this but has no independent reference to validate it against, so the value is
    /// withheld rather than published unproven. This is a <b>validation</b> task, not a computation task.</summary>
    public const string UnvalidatedReference = "unvalidated-reference";

    /// <summary>Not built yet.</summary>
    public const string NotImplemented = "not-implemented";

    /// <summary>The Sun does not rise or set on the birth date at the birth latitude, so the day/night divisions a
    /// value is measured in do not exist. A fact about the input, not a gap in the engine.</summary>
    public const string NoSunriseOrSunset = "no-sunrise-or-sunset";

    /// <summary>Needs the planets' ecliptic latitudes, which the graha port does not publish (e.g. the victor of a
    /// planetary war, BPHS 27.20).</summary>
    public const string RequiresPlanetaryLatitude = "requires-planetary-latitude";
}

/// <summary>One withheld value and why.</summary>
public sealed record KundaliCalculationGap(string Path, string Reason);

/// <summary>
/// Declared accuracy envelope of the provider behind the calculation. Published with every result so a consumer
/// never has to know which provider produced a number - it is told.
/// </summary>
public sealed record KundaliAccuracyEnvelope(
    string EphemerisProvider,
    string TropicalLongitudeToleranceArcseconds,
    string Basis);

/// <summary>Conventions under which the results were produced. Held once, at the root of the result.</summary>
public sealed record KundaliCalculationConventions(
    string Ayanamsa,
    string Zodiac,
    string EphemerisProvider,
    KundaliAccuracyEnvelope Accuracy);

/// <summary>Inputs the engine accepts. Plain values only - the engine never resolves a profile or settings itself.</summary>
public sealed record KundaliCalculationRequest(
    DateOnly BirthDate,
    MyVedicStar.VedicProfiles.Shared.BirthTimeMode BirthTimeMode,
    TimeOnly? BirthTime,
    decimal Latitude,
    decimal Longitude,
    string TimezoneId,
    string Ayanamsa);

/// <summary>
/// Engine output. Every nullable is explained by an entry in <see cref="Gaps"/>; a caller can therefore never see an
/// absent value without also being told which of the three reasons applies.
/// </summary>
/// <param name="GrahaPositions">The publishable nine-graha section. Null only when the birth time is not exact, in which
/// case <see cref="Gaps"/> carries the matching reason. Present-and-withheld grahas are described inside it with their own
/// reason codes, so a partial section is still explained.</param>
public sealed record KundaliCalculationResult(
    KundaliCalculationConventions Conventions,
    double? SiderealSunLongitude,
    double? SiderealMoonLongitude,
    int? SunSign,
    int? MoonSign,
    IReadOnlyList<KundaliVimshottariPeriod>? VimshottariMahadashas,
    IReadOnlyList<KundaliYoginiPeriod>? YoginiPeriods,
    IReadOnlyList<KundaliCharaPeriod>? CharaSignPeriods,
    IReadOnlyList<KundaliCalculationGap> Gaps,
    KundaliGrahaPositions? GrahaPositions = null,
    double? SiderealAscendantLongitude = null);

/// <summary>
/// One Vimshottari mahadasha period. Both ends are UTC instants; presenting them in the profile's zone is the
/// caller's concern.
/// </summary>
/// <param name="IsRemainder">True for the birth period, which began before birth and so is not a full term.</param>
/// <summary>One Yogini period. <c>Ruler</c> is the planet; the period itself is named separately.</summary>
public sealed record KundaliYoginiPeriod(string Name, string Ruler, DateTimeOffset StartUtc,
    DateTimeOffset EndUtc, bool IsRemainder);

/// <summary>One K. N. Rao Chara mahadasha (see <see cref="CharaDasha"/>): the sign, its bounds and its length in years.</summary>
public sealed record KundaliCharaPeriod(string Sign, DateTimeOffset StartUtc, DateTimeOffset EndUtc, int Years);
public sealed record KundaliVimshottariPeriod(string Lord, DateTimeOffset StartUtc, DateTimeOffset EndUtc,
    bool IsRemainder);


/// <summary>
/// Reason codes for graha positions specifically. Deliberately narrower than <see cref="KundaliCalculationReasons"/> so a
/// consumer of the graha section is told <b>why</b> a graha is absent rather than only that it is.
/// </summary>
public static class KundaliGrahaReasons
{
    /// <summary>Computed, but no independent reference exists to bound its accuracy. Withheld rather than shipped with a
    /// guessed tolerance.</summary>
    public const string UnvalidatedReference = "unvalidated-reference";

    /// <summary>The provider behind the port cannot produce this graha.</summary>
    public const string NotImplemented = "not-implemented";

    /// <summary>No ayanamsa was resolvable, so no sidereal longitude can be formed.</summary>
    public const string AyanamsaUnavailable = "ayanamsa-unavailable";

    /// <summary>The birth time is not exact, so the positions are indeterminate.</summary>
    public const string RequiresExactBirthTime = "requires-exact-birth-time";
}

/// <summary>One graha's publishable position. <c>SiderealLongitude</c> is null exactly when <c>Reason</c> is non-null.</summary>
public sealed record KundaliGrahaPosition(
    string Graha,
    double? SiderealLongitude,
    string? Sign,
    decimal? DegreeWithinSign,
    bool? Retrograde,
    double? MeanDailyMotionDegrees,
    string? Reason);

/// <summary>The nine-graha section, with the accuracy envelope it was produced under.</summary>
public sealed record KundaliGrahaPositions(
    IReadOnlyList<KundaliGrahaPosition> Grahas,
    string NodeConvention,
    string AccuracySummary)
{
    /// <summary>Grahas with a published longitude. A caller counting the chart's placements reads this, not the list.</summary>
    public IReadOnlyList<KundaliGrahaPosition> Published =>
        Grahas.Where(graha => graha.SiderealLongitude.HasValue).ToArray();

    /// <summary>Grahas withheld, with reasons, so an absence is never silent.</summary>
    public IReadOnlyList<KundaliGrahaPosition> Withheld =>
        Grahas.Where(graha => !graha.SiderealLongitude.HasValue).ToArray();
}

/// <summary>
/// KUN-14 (api#210): one Varshaphal (annual chart) - the sidereal solar return for one year and the grahas at it.
/// </summary>
/// <remarks>
/// Every nullable is explained by an entry in <see cref="Gaps"/>, exactly as for <see cref="KundaliCalculationResult"/>.
/// The annual ascendant and Muntha depend on the ascendant and are published only under the same reference gate as the
/// natal one; when it is closed they appear in <see cref="Gaps"/> rather than as values, so the chart never carries one
/// the natal chart refuses to publish. The lord of the year needs both ascendants and the seven grahas, and is a gap
/// whenever one of them is.
/// </remarks>
/// <param name="Year">The Gregorian year whose birthday the return falls on or beside.</param>
/// <param name="CompletedYears">Whole years completed at the return; the Varsha number.</param>
/// <param name="ReturnInstantUtc">The solar-return instant, or null when it could not be found.</param>
/// <param name="NatalSunSiderealLongitude">The natal sidereal solar longitude the return is measured against.</param>
/// <param name="AyanamsaDegrees">The ayanamsa at the return instant.</param>
/// <param name="Grahas">The nine grahas at the return, under the same publication gate as the natal chart.</param>
/// <param name="Gaps">Why each absent value is absent.</param>
/// <param name="AnnualAscendantSiderealLongitude">The sidereal ascendant at the return, for the birth place.</param>
/// <param name="MunthaSign">Zero-based sign (0 = Aries) of the Muntha: natal ascendant sign plus completed years.</param>
/// <param name="YearLord">The lord of the year (Varsheshwara), when every input it needs is published.</param>
public sealed record KundaliAnnualChartResult(
    int Year,
    int CompletedYears,
    DateTimeOffset? ReturnInstantUtc,
    double? NatalSunSiderealLongitude,
    double? AyanamsaDegrees,
    KundaliGrahaPositions? Grahas,
    IReadOnlyList<KundaliCalculationGap> Gaps,
    double? AnnualAscendantSiderealLongitude = null,
    int? MunthaSign = null,
    KundaliYearLord? YearLord = null);

/// <summary>The lord of the year as <see cref="Varsheshwara"/> chose it.</summary>
/// <param name="Graha">The year lord.</param>
/// <param name="Rule">The <see cref="Varsheshwara.Rules"/> code that decided it.</param>
/// <param name="DayReturn">Whether the return fell by day.</param>
/// <param name="VishwaBala">The year lord's Pancha-vargiya bala, in units.</param>
public sealed record KundaliYearLord(string Graha, string Rule, bool DayReturn, double VishwaBala);

/// <summary>The Varshaphal paths the engine reports gaps under. Stable: the UI labels them.</summary>
public static class KundaliAnnualChartPaths
{
    public const string ReturnInstant = "varshaphal/solar-return/instant-utc";
    public const string NatalSun = "varshaphal/natal/sun";
    public const string Ascendant = "varshaphal/annual/ascendant";
    public const string Muntha = "varshaphal/annual/muntha";
    public const string YearLord = "varshaphal/annual/year-lord";

    /// <summary>The path of one graha at the return, e.g. <c>varshaphal/annual/sun</c>.</summary>
    public static string Graha(string graha) => $"varshaphal/annual/{graha.ToLowerInvariant()}";
}
