using MyVedicStar.Astronomy.Calculation;
using MyVedicStar.Astronomy.Core;
using MyVedicStar.Kundali.Shared;
using NodaTime;
using MyVedicStar.VedicProfiles.Shared;

namespace MyVedicStar.Kundali.Calculation;

/// <summary>
/// KUN-20: sun/moon sidereal longitudes with their signs, the nine-graha positions, and the Vimshottari and Yogini
/// dasha sequences.
/// </summary>
/// <remarks>
/// <para>Pure calculation. It resolves no profile, no settings, no database and no clock - everything arrives as
/// plain values, so identical inputs always produce identical output.</para>
/// <para>Depends on <see cref="IEphemeris"/>, <see cref="IGrahaPositionsProvider"/> and <see cref="IAyanamsa"/>, not on
/// their implementations: a higher-precision provider is selected through configuration and this code is unchanged.</para>
/// </remarks>
public sealed class KundaliEngine(IEphemeris ephemeris, IAyanamsa lahiri) : IKundaliEngine
{
    /// <summary>The request's ayanamsa (the account setting): the host's Lahiri, or Raman / Krishnamurti.</summary>
    private IAyanamsa AyanamsaFor(KundaliCalculationRequest request) => KundaliAyanamsas.Resolve(lahiri, request.Ayanamsa);

    /// <summary>
    /// Optional graha surface. A caller that only wants Sun/Moon does not have to supply one; when it is absent the graha
    /// section is withheld with <c>not-implemented</c> rather than omitted, so the absence is still explained.
    /// </summary>
    public IGrahaPositionsProvider? GrahaProvider { get; init; }

    /// <summary>Independent reference values the envelope may assert. Supplied by composition, never hard-coded here.</summary>
    public IReadOnlyList<PlanetaryReference> PlanetaryReferences { get; init; } = [];

    /// <summary>
    /// Independent tropical-ascendant references. The ascendant is published only when the engine reproduces every one
    /// of them within its tolerance; an empty set keeps it withheld as <c>unvalidated-reference</c>.
    /// </summary>
    public IReadOnlyList<AscendantReference> AscendantReferences
    {
        get => _ascendantReferences;
        init
        {
            _ascendantReferences = value ?? throw new ArgumentNullException(nameof(value));
            _ascendantValidation = new Lazy<AscendantValidation>(() => AscendantCalculator.Validate(value));
        }
    }

    private readonly IReadOnlyList<AscendantReference> _ascendantReferences = [];
    private readonly Lazy<AscendantValidation> _ascendantValidation = new(() => AscendantValidation.None);

    /// <summary>The outcome of the ascendant gate for this engine's reference set, computed once.</summary>
    public AscendantValidation AscendantValidation => _ascendantValidation.Value;

    /// <summary>Full circle in degrees.</summary>
    private const double CircleDegrees = 360.0;

    /// <summary>Degrees per zodiac sign. Whole-sign division, per the approved conventions.</summary>
    private const double DegreesPerSign = 30.0;

    public KundaliCalculationResult Calculate(KundaliCalculationRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);

        var gaps = new List<KundaliCalculationGap>();

        // A time-dependent result cannot be produced from an approximate or unknown birth time. Suppress it and say
        // so - computing from a midpoint or an assumed instant would be a fabricated Ascendant, which is worse than
        // an absent one.
        var hasExactTime = request.BirthTimeMode == BirthTimeMode.Known && request.BirthTime.HasValue;

        var conventions = BuildConventions(request);

        if (!hasExactTime)
        {
            AddGap(gaps, nameof(KundaliCalculationResult.SiderealSunLongitude),
                KundaliCalculationReasons.RequiresExactBirthTime);
            AddGap(gaps, nameof(KundaliCalculationResult.SiderealMoonLongitude),
                KundaliCalculationReasons.RequiresExactBirthTime);
            AddGap(gaps, nameof(KundaliCalculationResult.SunSign),
                KundaliCalculationReasons.RequiresExactBirthTime);
            AddGap(gaps, nameof(KundaliCalculationResult.MoonSign),
                KundaliCalculationReasons.RequiresExactBirthTime);

            // Dashas are anchored on the birth instant and selected by the moon's position at it, so an inexact
            // birth time makes the whole sequence indeterminate - not merely the fine detail of it.
            AddGap(gaps, nameof(KundaliCalculationResult.VimshottariMahadashas),
                KundaliCalculationReasons.RequiresExactBirthTime);
            AddGap(gaps, nameof(KundaliCalculationResult.YoginiPeriods),
                KundaliCalculationReasons.RequiresExactBirthTime);
            AddGap(gaps, nameof(KundaliCalculationResult.CharaSignPeriods),
                KundaliCalculationReasons.RequiresExactBirthTime);
            AddGap(gaps, nameof(KundaliCalculationResult.GrahaPositions),
                KundaliCalculationReasons.RequiresExactBirthTime);
            // The ascendant moves a degree every four minutes: an inexact birth time makes it indeterminate, whatever
            // the validation state of the method.
            AddGap(gaps, AscendantPath, KundaliCalculationReasons.RequiresExactBirthTime);

            return new KundaliCalculationResult(conventions, null, null, null, null, null, null, null, gaps);
        }

        // One resolution of the local wall clock to an instant, shared by the astronomy and the dasha anchor: two
        // independent conversions could disagree across a DST boundary.
        var birthInstant = ResolveBirthInstant(request);
        var julianDayUt = JulianDay.FromInstant(birthInstant);
        var ayanamsaDegrees = AyanamsaFor(request).GetDegrees(julianDayUt);

        var sunTropical = ephemeris.GetSunLongitude(julianDayUt);
        var moonTropical = ephemeris.GetMoonLongitude(julianDayUt);

        // Tropical to sidereal. A single named conversion so the direction of the subtraction is not open to
        // interpretation at each call site.
        var sunSidereal = Normalize(sunTropical - ayanamsaDegrees);
        var moonSidereal = Normalize(moonTropical - ayanamsaDegrees);

        // Published only when the method reproduces the independent reference set and the birth latitude lies inside
        // the band those references cover; otherwise withheld as unvalidated-reference - a validation gap, not a
        // birth-time one.
        var ascendant = SiderealAscendantAt(julianDayUt, ayanamsaDegrees, request);
        if (ascendant is null)
            AddGap(gaps, AscendantPath, KundaliCalculationReasons.UnvalidatedReference);

        var periods = VimshottariDasha.BuildMahadashas(moonSidereal, birthInstant);
        var mahadashas = periods
            .Select(period => new KundaliVimshottariPeriod(period.Lord, period.StartUtc.ToDateTimeOffset(),
                period.EndUtc.ToDateTimeOffset(), period.IsRemainder))
            .ToArray();

        var yogini = YoginiDasha.BuildLifetime(moonSidereal, birthInstant)
            .Select(period => new KundaliYoginiPeriod(period.Name, period.Ruler,
                period.StartUtc.ToDateTimeOffset(), period.EndUtc.ToDateTimeOffset(), period.IsRemainder))
            .ToArray();

        var grahas = BuildGrahaPositions(julianDayUt, ayanamsaDegrees, request.Ayanamsa, gaps);

        // K. N. Rao's Chara dasha (see CharaDasha) is counted from the Lagna to each sign's lord, so it needs the
        // published ascendant and all nine published grahas; with any of them withheld it inherits that gate.
        var chara = BuildCharaPeriods(ascendant, grahas, birthInstant);
        if (chara is null)
            AddGap(gaps, nameof(KundaliCalculationResult.CharaSignPeriods),
                KundaliCalculationReasons.UnvalidatedReference);

        return new KundaliCalculationResult(conventions, sunSidereal, moonSidereal,
            SignOf(sunSidereal), SignOf(moonSidereal), mahadashas, yogini, chara, gaps, grahas, ascendant);
    }

    /// <summary>The nine graha names Chara dasha counts to, Rahu and Ketu included for Scorpio and Aquarius.</summary>
    private static readonly string[] NineGrahas =
        ["Sun", "Moon", "Mars", "Mercury", "Jupiter", "Venus", "Saturn", "Rahu", "Ketu"];

    /// <summary>Published longitudes of the named grahas, or null when any of them is withheld.</summary>
    private static Dictionary<string, double>? PublishedLongitudes(KundaliGrahaPositions? grahas,
        IReadOnlyList<string> names)
    {
        var published = (grahas?.Published ?? [])
            .ToDictionary(graha => graha.Graha, graha => graha.SiderealLongitude!.Value, StringComparer.Ordinal);
        return names.All(published.ContainsKey)
            ? names.ToDictionary(name => name, name => published[name], StringComparer.Ordinal)
            : null;
    }

    private static IReadOnlyList<KundaliCharaPeriod>? BuildCharaPeriods(double? ascendant,
        KundaliGrahaPositions? grahas, Instant birthInstant)
    {
        if (ascendant is not { } lagna || PublishedLongitudes(grahas, NineGrahas) is not { } longitudes)
            return null;

        return CharaDasha.BuildRaoMahadashas(SignOf(lagna), longitudes, birthInstant)
            .Select(period => new KundaliCharaPeriod(period.Sign, period.StartUtc.ToDateTimeOffset(),
                period.EndUtc.ToDateTimeOffset(), period.Years))
            .ToArray();
    }

    /// <summary>The gap path the ascendant is reported under. Stable: the facade and its tests bind to it.</summary>
    public const string AscendantPath = "Ascendant";

    /// <summary>
    /// The sidereal ascendant at an instant for the request's place, or null when the gate does not allow it: no
    /// validated reference set, or a latitude outside the band the references prove.
    /// </summary>
    private double? SiderealAscendantAt(double julianDayUt, double ayanamsaDegrees, KundaliCalculationRequest request)
    {
        var latitude = (double)request.Latitude;
        if (!AscendantValidation.Covers(latitude))
            return null;

        var tropical = AscendantCalculator.TropicalLongitude(julianDayUt, latitude, (double)request.Longitude);
        return Normalize(tropical - ayanamsaDegrees);
    }

    /// <summary>
    /// KUN-14 (api#210): the Varshaphal for one year - the sidereal solar return and the grahas at it.
    /// </summary>
    /// <remarks>
    /// <para>The natal Sun and the return are measured under the same ayanamsa, so a sidereal return is a sidereal
    /// return and not a tropical one relabelled. The return is the one inside the requested calendar year.</para>
    /// <para><paramref name="knownReturnUtc"/> is a return already found and persisted for this input and year. When it
    /// is supplied the search is skipped and the chart is cast at that instant, so a stored year is read rather than
    /// recomputed.</para>
    /// </remarks>
    public KundaliAnnualChartResult CalculateAnnualChart(KundaliCalculationRequest request, int year,
        DateTimeOffset? knownReturnUtc = null)
    {
        ArgumentNullException.ThrowIfNull(request);

        var gaps = new List<KundaliCalculationGap>();
        var completedYears = year - request.BirthDate.Year;

        // The return is anchored on the birth instant, so an inexact birth time makes every annual value
        // indeterminate, exactly as it does the dashas.
        if (request.BirthTimeMode != BirthTimeMode.Known || !request.BirthTime.HasValue)
        {
            AddGap(gaps, KundaliAnnualChartPaths.ReturnInstant, KundaliCalculationReasons.RequiresExactBirthTime);
            AddGap(gaps, KundaliAnnualChartPaths.NatalSun, KundaliCalculationReasons.RequiresExactBirthTime);
            return new KundaliAnnualChartResult(year, completedYears, null, null, null, null, gaps);
        }

        var ayanamsa = AyanamsaFor(request);
        var birthJulianDay = JulianDay.FromInstant(ResolveBirthInstant(request));
        var natalSun = SiderealSunAt(birthJulianDay, ayanamsa);
        var natalAscendant = SiderealAscendantAt(birthJulianDay, ayanamsa.GetDegrees(birthJulianDay), request);

        // The astronomy package's solver, which round-trips the engine to within 3 arcseconds and keeps the return
        // inside the requested year (its own tests pin both).
        var returnJulianDay = knownReturnUtc is { } known
            ? JulianDay.FromInstant(Instant.FromDateTimeOffset(known))
            : SolarReturn.Find(natalSun, year, ephemeris, ayanamsa);

        // Muntha: the natal ascendant's sign advanced one sign per completed year (Tajika). It needs no return
        // instant, only the natal ascendant, so it inherits that gate and nothing else.
        int? muntha = natalAscendant is { } natal ? (SignOf(natal) + (completedYears % 12) + 12) % 12 : null;
        if (muntha is null)
            AddGap(gaps, KundaliAnnualChartPaths.Muntha, KundaliCalculationReasons.UnvalidatedReference);

        if (returnJulianDay is not { } returnDay)
        {
            AddGap(gaps, KundaliAnnualChartPaths.ReturnInstant, KundaliCalculationReasons.NotImplemented);
            AddGap(gaps, KundaliAnnualChartPaths.Ascendant, KundaliCalculationReasons.NotImplemented);
            return new KundaliAnnualChartResult(year, completedYears, null, natalSun, null, null, gaps,
                MunthaSign: muntha);
        }

        var ayanamsaAtReturn = ayanamsa.GetDegrees(returnDay);

        // The annual ascendant is cast for the birth place at the return instant, under the same gate as the natal one.
        var annualAscendant = SiderealAscendantAt(returnDay, ayanamsaAtReturn, request);
        if (annualAscendant is null)
            AddGap(gaps, KundaliAnnualChartPaths.Ascendant, KundaliCalculationReasons.UnvalidatedReference);

        var natalGaps = new List<KundaliCalculationGap>();
        var grahas = BuildGrahaPositions(returnDay, ayanamsaAtReturn, request.Ayanamsa, natalGaps);

        // The natal graha gap paths name the natal section; re-home them under the annual paths so a reader binds each
        // reason to the annual value it explains.
        foreach (var graha in grahas?.Withheld ?? [])
            AddGap(gaps, KundaliAnnualChartPaths.Graha(graha.Graha),
                graha.Reason?.StartsWith(GrahaReasonCodes.NotImplemented, StringComparison.Ordinal) == true
                    ? KundaliCalculationReasons.NotImplemented
                    : KundaliCalculationReasons.UnvalidatedReference);

        // The lord of the year (Varsheshwara): Tajika Neelakanthi's selection among the five office-bearers, which needs
        // the natal ascendant (Janma lagna, Muntha), the annual ascendant and the seven grahas at the return. Any of them
        // withheld withholds it under the same reason.
        var yearLord = natalAscendant is { } natalLagna && muntha is { } munthaSign && annualAscendant is { } annualLagna
                       && PublishedLongitudes(grahas, Tajika.Grahas) is { } sevenGrahas
            ? Varsheshwara.Select(SignOf(natalLagna), munthaSign, annualLagna, sevenGrahas)
            : null;
        if (yearLord is null)
            AddGap(gaps, KundaliAnnualChartPaths.YearLord, KundaliCalculationReasons.UnvalidatedReference);

        // A stored instant is echoed exactly; a Julian-day round trip would shift it by microseconds.
        return new KundaliAnnualChartResult(year, completedYears,
            knownReturnUtc ?? JulianDay.ToInstant(returnDay).ToDateTimeOffset(), natalSun, ayanamsaAtReturn, grahas,
            gaps, annualAscendant, muntha, yearLord is null
                ? null
                : new KundaliYearLord(yearLord.YearLord, yearLord.Rule, yearLord.DayReturn,
                    yearLord.Strengths[yearLord.YearLord].VishwaBala));
    }

    /// <summary>Sidereal solar longitude at a Julian Day UT, under the request's ayanamsa.</summary>
    private double SiderealSunAt(double julianDayUt, IAyanamsa ayanamsa) =>
        Normalize(ephemeris.GetSunLongitude(julianDayUt) - ayanamsa.GetDegrees(julianDayUt));

    /// <summary>
    /// The nine-graha section. The gate that decides which longitudes may be published lives in
    /// <see cref="GrahaPositionsResolver"/>, not here: this method only adapts the astronomy vocabulary to the Kundali one.
    /// </summary>
    private KundaliGrahaPositions? BuildGrahaPositions(double julianDayUt, double ayanamsaDegrees, string? ayanamsaName,
        List<KundaliCalculationGap> gaps)
    {
        if (GrahaProvider is null)
        {
            AddGap(gaps, nameof(KundaliCalculationResult.GrahaPositions), KundaliCalculationReasons.NotImplemented);
            return null;
        }

        var conventions = new GrahaConventions("Sidereal", AyanamsaLabel(ayanamsaName), ayanamsaDegrees.ToString("0.######",
                System.Globalization.CultureInfo.InvariantCulture), KundaliNodeConvention,
            "analytical", "Grahas are geocentric; whole-sign houses are counted from the ascendant only when it is published.");
        var resolved = new GrahaPositionsResolver(GrahaProvider)
            .Resolve(julianDayUt, ayanamsaDegrees, conventions, PlanetaryReferences);

        AddGrahaGaps(gaps, resolved);

        var positions = resolved.Grahas.Select(graha => new KundaliGrahaPosition(graha.Graha.ToString(),
            graha.SiderealLongitude,
            graha.Sign is { } sign ? SignName(sign) : null,
            graha.DegreeWithinSign is { } degrees ? (decimal)Math.Round(degrees, 4) : null,
            graha.Retrograde,
            graha.MeanDailyMotionDegrees,
            graha.Reason)).ToArray();

        return new KundaliGrahaPositions(positions, KundaliNodeConvention, Summary(resolved.Accuracy));
    }

    private static void AddGrahaGaps(List<KundaliCalculationGap> gaps, GrahaPositionsResult resolved)
    {
        // A graha absent from the envelope's per-body set is reported once, at its own path, so a caller can bind the
        // reason to the field it chose not to render instead of parsing one aggregate code.
        foreach (var graha in resolved.Grahas.Where(graha => !graha.SiderealLongitude.HasValue))
        {
            AddGap(gaps, $"{nameof(KundaliCalculationResult.GrahaPositions)}.{graha.Graha}",
                graha.Status == GrahaReasonCodes.NotImplemented
                    ? KundaliCalculationReasons.NotImplemented
                    : KundaliCalculationReasons.UnvalidatedReference);
        }
    }

    /// <summary>
    /// One sentence a caller can publish. Built from the envelope rather than restated, so the summary cannot claim more
    /// than the envelope does.
    /// </summary>
    private static string Summary(GrahaAccuracyEnvelope accuracy)
    {
        var asserted = accuracy.PerBodyArcseconds
            .OrderBy(pair => pair.Key, StringComparer.Ordinal)
            .Select(pair => $"{pair.Key} {pair.Value.ToString("0.###", System.Globalization.CultureInfo.InvariantCulture)} arcsec")
            .ToArray();
        return asserted.Length == 0
            ? "No graha tolerance is asserted: no independent reference values are checked in. Longitudes for Mars, "
              + "Mercury, Jupiter, Venus, Saturn, Rahu and Ketu are withheld as unvalidated-reference."
            : $"Asserted tolerances: {string.Join(", ", asserted)}. All other grahas are withheld as unvalidated-reference.";
    }

    /// <summary>Sign name from the wired sign table, so the graha section and a chart cannot disagree about a label.</summary>
    private static string SignName(int sign) => MyVedicStar.Kundali.Shared.KundaliSigns.NameOf(sign);

    private const string KundaliNodeConvention = "MeanNode";

    /// <summary>Zero-based sign index. 0 = Aries. Whole-sign, so the boundary belongs to the later sign.</summary>
    internal static int SignOf(double siderealLongitude) =>
        (int)Math.Floor(Normalize(siderealLongitude) / DegreesPerSign) % 12;

    /// <summary>Wraps a longitude into [0, 360). Negative inputs wrap forward rather than clamping.</summary>
    internal static double Normalize(double degrees)
    {
        var wrapped = degrees % CircleDegrees;
        return wrapped < 0 ? wrapped + CircleDegrees : wrapped;
    }

    internal static Instant ResolveBirthInstant(KundaliCalculationRequest request)
    {
        // The birth date and time are local wall-clock values in the profile's own zone, so the offset is resolved
        // through the zone rather than assumed to be UTC.
        var zone = DateTimeZoneProviders.Tzdb[request.TimezoneId];
        var localDate = new LocalDate(request.BirthDate.Year, request.BirthDate.Month, request.BirthDate.Day);
        var localTime = new LocalTime(request.BirthTime!.Value.Hour, request.BirthTime.Value.Minute,
            request.BirthTime.Value.Second);
        var zoned = zone.AtLeniently(localDate.At(localTime));
        return zoned.ToInstant();
    }

    /// <summary>Display name of the ayanamsa actually used ("Lahiri", "Raman", "Krishnamurti").</summary>
    private static string AyanamsaLabel(string? setting) => KundaliAyanamsas.Effective(setting) switch
    {
        KundaliAyanamsas.Raman => "Raman",
        KundaliAyanamsas.Krishnamurti => "Krishnamurti",
        KundaliAyanamsas.TrueChitra => "True Chitra",
        _ => "Lahiri",
    };

    /// <summary>The request's own name when it was calculated as asked; the effective name when it was not (true-chitra).</summary>
    private static string PublishedAyanamsa(string? setting)
    {
        var effective = KundaliAyanamsas.Effective(setting);
        return string.Equals(setting?.Trim(), effective, StringComparison.OrdinalIgnoreCase) ? setting! : effective;
    }

    private static KundaliCalculationConventions BuildConventions(KundaliCalculationRequest request) =>
        new(PublishedAyanamsa(request.Ayanamsa), "Sidereal", "analytical",
            new KundaliAccuracyEnvelope("analytical", "1 arcsecond (Sun), 3 arcseconds (Moon)",
                "Meeus Astronomical Algorithms worked examples; see parity-fixtures.json"));

    private static void AddGap(List<KundaliCalculationGap> gaps, string path, string reason) =>
        gaps.Add(new KundaliCalculationGap(path, reason));
}

/// <summary>The engine contract. Pure: plain values in, plain values out, no ambient state.</summary>
public interface IKundaliEngine
{
    KundaliCalculationResult Calculate(KundaliCalculationRequest request);

    /// <summary>KUN-14 (api#210): the Varshaphal for one year. See <see cref="KundaliEngine.CalculateAnnualChart"/>.</summary>
    KundaliAnnualChartResult CalculateAnnualChart(KundaliCalculationRequest request, int year,
        DateTimeOffset? knownReturnUtc = null);
}

