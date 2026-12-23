using MyVedicStar.Astronomy.Calculation;
using MyVedicStar.Astronomy.Core;
using NodaTime;

namespace MyVedicStar.Kundali.Calculation;

/// <summary>
/// Transit windows and Sade Sati intervals computed for an explicit reference instant.
/// </summary>
/// <remarks>
/// <para><b>Nothing here reads a clock.</b> Every method takes the instant it works from, so a caller can reproduce a
/// past answer exactly - which is the difference between a test and a demonstration.</para>
/// <para><b>Signs, not degrees, define ingress.</b> A window opens and closes when the graha crosses a 30-degree
/// sidereal boundary. That is a well-defined geometric event, unlike an aspect "orb", and it is the same boundary the
/// chart section uses.</para>
/// <para><b>Why Saturn and Jupiter only.</b> Sade Sati is a Saturn transit by definition, and the classical Jupiter
/// transits are the other slow-body event a reader plans around. Windows for fast bodies would be noise, so they are
/// not offered rather than offered and then filtered by the caller.</para>
/// </remarks>
public sealed class TransitCalculator(IGrahaPositionsProvider grahas, IAyanamsa ayanamsa)
{
    /// <summary>The same calculator read in the account's ayanamsa (see <see cref="KundaliAyanamsas"/>), so a transit
    /// and the natal chart it is compared with are always in one zodiac.</summary>
    public TransitCalculator For(string? ayanamsaSetting) => new(grahas, KundaliAyanamsas.Resolve(ayanamsa, ayanamsaSetting));

    /// <summary>Half-width of the instant search, in days. One day is far below the shortest window this class
    /// reports (Saturn spends months in a sign), and keeps the search to a handful of evaluations.</summary>
    private const double SearchStepDays = 1.0;

    /// <summary>Bisection stop: one second of time. Beyond this the boundary is finer than any published time.</summary>
    private const double BoundaryToleranceDays = 1.0 / 86400.0;

    /// <summary>Width the regula-falsi pre-search narrows a crossing to before the bisection runs: about ten
    /// milliseconds, far inside the bisection's one-second tolerance, so few bisection midpoints land inside it.</summary>
    private const double PinToleranceDays = 1.0e-7;

    /// <summary>Hard stop for the pre-search. It normally converges in four to six steps; the cap only bounds a
    /// pathological ephemeris, and a wider pair is still correct.</summary>
    private const int MaximumPinIterations = 24;

    /// <summary>Upper bound on remembered boundaries, so a long-lived instance cannot grow without limit.</summary>
    private const int MaximumRememberedBoundaries = 4096;

    /// <summary>Boundaries already bisected, keyed by the bracket that produced them. Windows and Sade Sati walk the
    /// same whole-day grid from the reference instant, so a Saturn ingress found by one is reused by the other.</summary>
    private readonly Dictionary<BoundaryKey, Instant> boundaries = [];

    private readonly record struct BoundaryKey(string Graha, Instant BracketEnd, int SignBefore);

    /// <summary>
    /// KUN-13: the sign windows for one graha around a reference instant.
    /// </summary>
    /// <param name="graha">Saturn or Jupiter. Any other graha is refused rather than computed and filtered.</param>
    /// <param name="referenceInstantUtc">The instant the caller is asking about.</param>
    /// <param name="windowDays">How far either side to search. Bounded by the caller so the cost is explicit.</param>
    public IReadOnlyList<GrahaSignWindow> WindowsAround(string graha, Instant referenceInstantUtc, int windowDays)
    {
        if (graha is not ("Saturn" or "Jupiter"))
            throw new ArgumentOutOfRangeException(nameof(graha), graha,
                "Transit windows are computed for Saturn and Jupiter only.");
        if (windowDays is < 1 or > 366 * 4)
            throw new ArgumentOutOfRangeException(nameof(windowDays), windowDays,
                "A transit window search must cover between 1 day and 4 years.");

        return Windows(graha, referenceInstantUtc, Duration.FromDays(windowDays));
    }

    /// <summary>
    /// KUN-13: the Sade Sati interval that contains <paramref name="referenceInstantUtc"/>, or the next one if that
    /// instant falls between phases.
    /// </summary>
    /// <param name="moonSiderealLongitude">The natal Moon longitude. The natal sign is derived from it here, not by the
    /// caller, so two call sites cannot disagree about which sign the phases are measured from.</param>
    /// <param name="referenceInstantUtc">The instant the caller is asking about. Before the first Saturn ingress into
    /// the 12th-from-Moon sign, this is how far back to look for the interval in progress.</param>
    public SadeSatiInterval? SadeSati(double moonSiderealLongitude, Instant referenceInstantUtc)
    {
        var moonSign = SignIndex(moonSiderealLongitude);
        var risingSign = (moonSign + 11) % 12;

        // Saturn's sidereal period is about 29.46 years and the span covers all three signs, so the interval that
        // contains the reference starts at most one Saturn revolution before it. Search that far back, plus a margin
        // for an interval that opens just after the reference.
        var searchFrom = referenceInstantUtc - Duration.FromDays(366 * 30);
        var searchTo = referenceInstantUtc + Duration.FromDays(366 * 4);

        // Only the three Sade Sati signs' windows are used below, so the walk is told so: it then crosses the other nine
        // signs in long provably-safe strides instead of pinning every ingress among them. The windows it does return
        // are the same instants a full walk would produce.
        var windows = Windows("Saturn", searchFrom, searchTo - searchFrom,
            [risingSign, moonSign, (moonSign + 1) % 12]);
        var phases = windows
            .Where(window => window.Sign == NameOf(risingSign) || window.Sign == NameOf(moonSign)
                             || window.Sign == NameOf((moonSign + 1) % 12))
            .Select(window => new SadeSatiPhaseWindow(PhaseOf(window.Sign, moonSign), window.Sign, NameOf(moonSign),
                window.StartUtc, window.EndUtc))
            .ToArray();

        if (phases.Length == 0)
            return null;

        // An interval is the run of consecutive phases that includes the reference instant, or the next run when the
        // reference falls in the gap between two intervals. Saturn leaves the 2nd sign and returns to it only after a
        // full revolution, so consecutive phases in the sorted list belong to the same interval unless more than a
        // year separates them.
        var groups = GroupIntoIntervals(phases);
        var reference = referenceInstantUtc.ToDateTimeOffset();
        var interval = groups.FirstOrDefault(group => group[0].StartUtc <= reference
                                                     && group[^1].EndUtc > reference)
                       ?? groups.FirstOrDefault(group => group[0].StartUtc > reference)
                       ?? [];
        if (interval.Length == 0)
            return null;

        return new SadeSatiInterval(NameOf(moonSign), interval[0].StartUtc, interval[^1].EndUtc,
            IsPartial: interval[0].StartUtc == ToDto(searchFrom) || interval[^1].EndUtc == ToDto(searchTo),
            interval);
    }

    /// <summary>
    /// The sign index the slow graha occupies at an instant. Exposed because the section response reports the transit
    /// sign directly and must use this same conversion.
    /// </summary>
    public int TransitSign(string graha, Instant instant) => SignIndex(SiderealLongitude(graha, instant));

    /// <summary>
    /// Every graha's sidereal position at an instant, in one provider call: longitude and motion, or the provider's
    /// reason when it withheld either. For the gochar table, where all nine bodies are read at once.
    /// </summary>
    public IReadOnlyList<(string Graha, double? Longitude, bool? IsRetrograde, string? Reason)> AllPositions(
        Instant instant)
    {
        var julianDayUt = JulianDay.FromInstant(instant);
        return grahas.GetSiderealPositions(julianDayUt, ayanamsa.GetDegrees(julianDayUt))
            .Select(entry => (entry.Graha.ToString(), entry.SiderealLongitude, entry.Retrograde,
                entry.SiderealLongitude is null || entry.Retrograde is null ? $"{entry.Status}: {entry.Reason}" : null))
            .ToArray();
    }

    /// <summary>
    /// The slow graha's sidereal longitude and retrograde state at an instant, under the calculator's own ayanamsa.
    /// Exposed as a pair because both come from the same position and a caller that had one but not the other would
    /// have to recompute - or, worse, infer retrograde from a sign change, which is a different property.
    /// </summary>
    /// <exception cref="InvalidOperationException">The engine withheld the position; the caller reports the gap.</exception>
    public (double Longitude, bool IsRetrograde) TransitPosition(string graha, Instant instant)
    {
        var julianDayUt = JulianDay.FromInstant(instant);
        var wanted = Enum.Parse<Graha>(graha, ignoreCase: false);
        var position = grahas.GetSiderealPositions(julianDayUt, ayanamsa.GetDegrees(julianDayUt))
            .Single(entry => entry.Graha == wanted);

        // Same rule as SiderealLongitude: a withheld value is not a zero, and the reason must reach the caller.
        if (position.SiderealLongitude is not { } longitude)
        {
            throw new InvalidOperationException(
                $"{graha} has no published sidereal longitude ({position.Status}: {position.Reason}).");
        }

        // Retrograde is the engine's own verdict from the finite difference of this same quantity. If it is withheld
        // while the longitude is published we cannot state the motion, and inferring it would be inventing a value.
        if (position.Retrograde is not { } retrograde)
        {
            throw new InvalidOperationException(
                $"{graha} has a published longitude but no measured motion ({position.Status}: {position.Reason}).");
        }

        return (longitude, retrograde);
    }

    private static SadeSatiPhaseWindow[][] GroupIntoIntervals(IReadOnlyList<SadeSatiPhaseWindow> phases)
    {
        var ordered = phases.OrderBy(phase => phase.StartUtc).ToArray();
        var groups = new List<List<SadeSatiPhaseWindow>>();
        foreach (var phase in ordered)
        {
            // A gap of more than a year between consecutive phases means Saturn has left the Sade Sati signs and
            // will not return for another revolution: that is a new interval, not a continuation.
            if (groups.Count == 0 || phase.StartUtc - groups[^1][^1].EndUtc > TimeSpan.FromDays(400))
                groups.Add([phase]);
            else
                groups[^1].Add(phase);
        }

        return groups.Select(group => group.ToArray()).ToArray();
    }

    /// <param name="onlySigns">When given, only windows in these signs are returned, and the walk may stride through
    /// the other signs without locating their ingresses. Null returns every window.</param>
    private IReadOnlyList<GrahaSignWindow> Windows(string graha, Instant from, Duration span,
        IReadOnlyList<int>? onlySigns = null)
    {
        var windows = new List<GrahaSignWindow>();
        var start = from;
        var end = start + span;
        var currentSign = TransitSign(graha, start);
        var windowStart = start;
        var maximumMotion = MaximumDailyMotion(graha);
        bool Wanted(int sign) => onlySigns is null || onlySigns.Contains(sign);

        // The scan visits the same whole-day grid as a plain day-by-day walk (start + 1d, start + 2d, ...) and stops at
        // the same last probe, so every sign change is bracketed by the same [probe - 1d, probe] pair and bisected to
        // the same instant. What changes is which grid points are evaluated: a graha that is d degrees from the nearest
        // edge that matters cannot reach it in fewer than d / (maximum daily motion) days, so the grid points in
        // between are known not to cross it without asking the ephemeris. Near an edge the skip shrinks to a single
        // day, which is exactly the old walk.
        var elapsed = SearchStepDays;
        while (elapsed <= span.TotalDays)
        {
            var probe = start + Duration.FromDays(elapsed);

            // Stop before the span end: a step that would probe beyond it must not emit a boundary that the closing
            // window then re-emits as a zero-length window at the same instant.
            if (probe > end || end - probe < Duration.FromDays(SearchStepDays))
                break;

            var longitude = SiderealLongitude(graha, probe);
            var sign = SignIndex(longitude);
            if (sign != currentSign)
            {
                // A change between two unwanted signs needs no instant: nobody reads that window. Otherwise the
                // previous grid day is in currentSign - either it was evaluated, or every day since the last
                // evaluation was proven to stay clear of a wanted sign, and a graha moving under one sign a day cannot
                // reach a wanted sign from any sign but an adjacent one - so the bracket is the one a daily walk forms.
                if (Wanted(currentSign) || Wanted(sign))
                {
                    var boundary = FindBoundary(graha, probe - Duration.FromDays(SearchStepDays), probe, currentSign,
                        longitude);
                    if (Wanted(currentSign))
                        windows.Add(new GrahaSignWindow(graha, NameOf(currentSign), ToDto(windowStart), ToDto(boundary)));
                    windowStart = boundary;
                }

                currentSign = sign;
                elapsed += SearchStepDays;
                continue;
            }

            elapsed += Wanted(sign)
                ? SafeSkipDays(ArcToOwnEdge(longitude, sign), maximumMotion)
                : SafeSkipDays(ArcToWantedSigns(longitude, onlySigns!), maximumMotion);
        }

        if (Wanted(currentSign))
            windows.Add(new GrahaSignWindow(graha, NameOf(currentSign), ToDto(windowStart), ToDto(end)));
        return windows;
    }

    /// <summary>Degrees from a longitude to the nearer edge of the sign it is in.</summary>
    private static double ArcToOwnEdge(double longitude, int sign)
    {
        var withinSign = (((longitude % 360d) + 360d) % 360d) - (sign * 30d);
        return Math.Min(withinSign, 30d - withinSign);
    }

    /// <summary>Degrees from a longitude outside every wanted sign to the nearest edge of any of them, either way round.</summary>
    private static double ArcToWantedSigns(double longitude, IReadOnlyList<int> wanted)
    {
        var normalized = ((longitude % 360d) + 360d) % 360d;
        var nearest = double.MaxValue;
        foreach (var sign in wanted)
        {
            var forward = (((sign * 30d) - normalized) % 360d + 360d) % 360d;          // to its first degree
            var backward = ((normalized - ((sign + 1) * 30d)) % 360d + 360d) % 360d;   // back to its last degree
            nearest = Math.Min(nearest, Math.Min(forward, backward));
        }

        return nearest;
    }

    /// <summary>
    /// Whole grid steps the scan may advance while provably not crossing an edge <paramref name="arcToEdge"/> degrees
    /// away: the arc divided by the graha's maximum daily motion, floored, and never less than one step.
    /// </summary>
    /// <remarks>
    /// Floored so that every skipped grid point lies strictly closer in time than the edge can be reached: at offset
    /// k &lt; skip the graha has moved at most k * maximum &lt; arc, so it is still in the sign. The probe AT the skip is
    /// evaluated, so a change there is bracketed by the preceding grid day exactly as a daily walk would bracket it.
    /// </remarks>
    private static double SafeSkipDays(double arcToEdge, double maximumMotion)
    {
        var steps = Math.Floor(arcToEdge / maximumMotion / SearchStepDays);
        return Math.Max(1d, steps) * SearchStepDays;
    }

    /// <summary>
    /// An upper bound on the graha's apparent geocentric sidereal motion, degrees per day. Saturn never exceeds about
    /// 0.13 deg/day and Jupiter about 0.25 deg/day (both near opposition-free direct motion at perihelion); the bounds
    /// carry a margin above those so a skip can never step over a sign edge. The ayanamsa drift (about 0.00004 deg/day)
    /// is far inside the margin.
    /// </summary>
    private static double MaximumDailyMotion(string graha) => graha switch
    {
        "Saturn" => 0.16,
        "Jupiter" => 0.30,
        _ => throw new ArgumentOutOfRangeException(nameof(graha), graha, "Only Saturn and Jupiter are scanned.")
    };

    /// <summary>
    /// Bisection between two instants known to hold different signs. Returns the first instant of the new sign.
    /// </summary>
    /// <remarks>
    /// <para>Deliberately the last instant of the old sign rather than the first of the new one. Windows are half-open
    /// [start, end), so an end value equal to the next start would make the boundary instant belong to both windows;
    /// returning the outgoing instant makes the tiling exact by construction instead of by a convention every caller
    /// has to remember.</para>
    /// <para><b>Same answer, fewer ephemeris calls.</b> The bisection below takes exactly the steps a plain
    /// bisection takes, to the same one-second tolerance, so its result is the same instant. Most of its midpoints are
    /// answered without the ephemeris: a regula-falsi search first pins the crossing between two evaluated instants a
    /// few milliseconds apart, and a midpoint on the old side of that pair is in the old sign, one on the new side is
    /// not (the crossing is single within a one-day bracket: a slow graha cannot leave a sign and return inside a day).
    /// Only a midpoint that falls inside the pinned pair is evaluated. A boundary already found for the same bracket is
    /// reused, which is what makes Saturn's ingress list nearly free after the Sade Sati search has walked the same
    /// grid.</para>
    /// </remarks>
    private Instant FindBoundary(string graha, Instant before, Instant after, int signBefore, double longitudeAfter)
    {
        var key = new BoundaryKey(graha, after, signBefore);
        lock (boundaries)
        {
            if (boundaries.TryGetValue(key, out var known))
                return known;
        }

        var (oldSide, newSide) = PinCrossing(graha, before, after, signBefore, longitudeAfter);

        var low = before;
        var high = after;
        while ((high - low).TotalDays > BoundaryToleranceDays)
        {
            var mid = low + Duration.FromTicks((high - low).BclCompatibleTicks / 2);
            var inOldSign = mid <= oldSide || (mid < newSide && TransitSign(graha, mid) == signBefore);
            if (inOldSign)
                low = mid;
            else
                high = mid;
        }

        lock (boundaries)
        {
            // Bounded: a calculator lives for one request scope, and a 34-year Saturn walk has a few dozen boundaries.
            if (boundaries.Count >= MaximumRememberedBoundaries)
                boundaries.Clear();
            boundaries[key] = high;
        }

        return high;
    }

    /// <summary>
    /// Narrows [<paramref name="before"/>, <paramref name="after"/>] to two evaluated instants, the first in
    /// <paramref name="signBefore"/> and the second not, no more than <see cref="PinToleranceDays"/> apart.
    /// </summary>
    /// <remarks>
    /// Illinois regula falsi on the arc inside the old sign (positive inside, zero on either edge, negative beyond),
    /// so a direct ingress and a retrograde one are the same search. Each probe is classified with the same sign test
    /// the bisection uses, never with the arc, so the pair is consistent with the bisection's own decisions. Should
    /// interpolation stall, the step falls back to the midpoint and the pair is still valid, merely wider.
    /// </remarks>
    private (Instant OldSide, Instant NewSide) PinCrossing(string graha, Instant before, Instant after, int signBefore,
        double longitudeAfter)
    {
        var low = before;
        var high = after;
        var arcLow = ArcInsideSign(SiderealLongitude(graha, low), signBefore);
        var arcHigh = ArcInsideSign(longitudeAfter, signBefore);
        var retained = 0;

        for (var iteration = 0; iteration < MaximumPinIterations && (high - low).TotalDays > PinToleranceDays;
             iteration++)
        {
            var span = (high - low).BclCompatibleTicks;
            var fraction = arcLow - arcHigh > 0 ? arcLow / (arcLow - arcHigh) : 0.5;
            if (!double.IsFinite(fraction) || fraction <= 0 || fraction >= 1)
                fraction = 0.5;

            var ticks = Math.Clamp((long)(span * fraction), 1, span - 1);
            var probe = low + Duration.FromTicks(ticks);
            var longitude = SiderealLongitude(graha, probe);
            var arc = ArcInsideSign(longitude, signBefore);

            if (SignIndex(longitude) == signBefore)
            {
                low = probe;
                arcLow = Math.Max(arc, 0);
                // Illinois: the end that did not move twice in a row has its weight halved, so the interpolation
                // cannot creep towards the root from one side only.
                if (retained == 1) arcHigh /= 2;
                retained = 1;
            }
            else
            {
                high = probe;
                arcHigh = Math.Min(arc, 0);
                if (retained == -1) arcLow /= 2;
                retained = -1;
            }
        }

        return (low, high);
    }

    /// <summary>Degrees from the longitude to the nearer edge of the sign: positive inside, negative outside.</summary>
    private static double ArcInsideSign(double longitude, int sign)
    {
        var fromCentre = ((((longitude - ((sign * 30d) + 15d)) % 360d) + 540d) % 360d) - 180d;
        return 15d - Math.Abs(fromCentre);
    }

    private double SiderealLongitude(string graha, Instant instant)
    {
        var julianDayUt = JulianDay.FromInstant(instant);
        var wanted = Enum.Parse<Graha>(graha, ignoreCase: false);
        var position = grahas.GetSiderealPositions(julianDayUt, ayanamsa.GetDegrees(julianDayUt))
            .Single(entry => entry.Graha == wanted);

        // A withheld position is not a zero: reporting a transit sign from an unvalidated longitude would present an
        // unproven number as a dated event. The caller that needs windows must have a published position.
        return position.SiderealLongitude
               ?? throw new InvalidOperationException(
                   $"{graha} has no published sidereal longitude ({position.Status}: {position.Reason}). "
                   + "A transit window cannot be computed from a withheld position.");
    }

    private static int SignIndex(double siderealLongitude) =>
        (int)Math.Floor(((siderealLongitude % 360d) + 360d) % 360d / 30d) % 12;

    private static string PhaseOf(string saturnSign, int moonSign) =>
        saturnSign == NameOf((moonSign + 11) % 12) ? SadeSatiPhase.Rising
        : saturnSign == NameOf(moonSign) ? SadeSatiPhase.Peak
        : SadeSatiPhase.Setting;

    private static string NameOf(int sign) => MyVedicStar.Kundali.Shared.KundaliSigns.NameOf(sign);

    private static DateTimeOffset ToDto(Instant instant) => instant.ToDateTimeOffset();
}