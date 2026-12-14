using MyVedicStar.Astronomy.Core;

namespace MyVedicStar.Astronomy.Jpl.Provider;

/// <summary>
/// Maps an application request onto the exact SPICE call arguments it implies.
/// </summary>
/// <remarks>
/// <para>
/// Separated from the engine so the convention decisions in
/// <c>astronomy/SPICE-COMPARISON-CONVENTIONS-282.md</c> live in one place that can be tested without a native
/// toolkit. Every mapping here is a convention choice; none is arithmetic.
/// </para>
/// <para>
/// This type is deliberately <b>not</b> configurable. A caller who could change the frame string or the aberration
/// argument at runtime could reintroduce the api#279 frame mismatch without touching the engine.
/// </para>
/// </remarks>
public static class SpiceConventions
{
    /// <summary>
    /// NAIF target names, each paired with the convention it actually requests.
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>Why every planet is requested at the planetary-system barycentre (api#282).</b> DE440 carries
    /// <c>1..9</c> (planetary-system barycentres) for all planets, but body centres (<c>199/299/499/599/699</c>) only
    /// for bodies without moons. Measured on the provisioned kernel: <c>499</c>, <c>599</c> and <c>699</c> are absent
    /// and CSPICE answers <c>SPICE(SPKINSUFFDATA)</c>, while <c>4</c>, <c>5</c> and <c>6</c> answer normally.
    /// </para>
    /// <para>
    /// This mapping was previously <b>inconsistent</b>: Jupiter and Saturn were already requested at their barycentres
    /// while Mars asked for the planet centre and therefore threw. Three bodies answered in barycentric coordinates
    /// and a fourth refused, on one kernel, with no recorded reason. The inconsistency was the defect; the choice is
    /// now made once, for every planet, and recorded here.
    /// </para>
    /// <para>
    /// <b>What this costs, stated rather than absorbed.</b> For Mercury and Venus the barycentre coincides with the
    /// centre to file precision — <b>measured</b>: 0.0 km separation, 0.000" worst and mean across the seven validation
    /// epochs — so nothing changes for them.
    /// </para>
    /// <para>
    /// For Mars, Jupiter and Saturn the barycentre is displaced from the planet centre by the moon-system mass. That
    /// offset is <b>DECLARED, NOT MEASURED</b>, and the distinction matters: DE440 carries no body-centre segment for
    /// these three (499/599/699 answer SPICE(SPKINSUFFDATA)), so there is nothing here to measure the offset against.
    /// It is bounded by the moon-system mass offset and nothing tighter. Reporting it as a measured value would make
    /// the substitution read smaller than it is — the quiet overstatement this mapping exists to prevent.
    /// </para>
    /// <para>
    /// What IS measured is that the substitution has no effect at these epochs: Jupiter and Saturn residuals are
    /// unchanged before and after the uniform mapping (16.471"/11.050" and 17.522"/11.387" max/mean in both runs), and
    /// Mercury/Venus are bit-identical. The residual tables that use this mapping state the barycentric basis in their
    /// header.
    /// </para>
    /// <para>
    /// Deliberately not configurable, for the api#279 reason: a caller able to change the target at run time could
    /// reintroduce a comparison-frame mismatch without touching the engine.
    /// </para>
    /// </remarks>
    public static string TargetName(CelestialBody body) => body switch
    {
        CelestialBody.Sun => "SUN",
        CelestialBody.Moon => "MOON",

        // Every planet is requested at its planetary-system barycentre. Convention per body:
        //   Mercury -> barycentre 1  (resolves to the body centre on DE440: measured 0.0000" offset)
        //   Venus   -> barycentre 2  (resolves to the body centre on DE440: measured 0.0000" offset)
        //   Mars    -> barycentre 4  (body centre 499 is NOT in DE440 - SPICE(SPKINSUFFDATA))
        //   Jupiter -> barycentre 5  (body centre 599 is NOT in DE440)
        //   Saturn  -> barycentre 6  (body centre 699 is NOT in DE440)
        //
        // Uniform on purpose. Before this, Jupiter and Saturn already answered at their barycentres *silently* while
        // Mars asked for a centre and threw - so the provider was neither centre-accurate nor consistently barycentric,
        // and Jupiter/Saturn residuals were being compared against a centre-based reference with nothing recording the
        // substitution. Choosing one convention for every planet makes that comparable and states it.
        CelestialBody.Mercury => "MERCURY BARYCENTER",
        CelestialBody.Venus => "VENUS BARYCENTER",
        CelestialBody.Mars => "MARS BARYCENTER",
        CelestialBody.Jupiter => "JUPITER BARYCENTER",
        CelestialBody.Saturn => "SATURN BARYCENTER",

        _ => throw new AstronomyNotSupportedException($"Body '{body}' has no SPICE 0-8 target mapping.")
    };

    /// <summary>Whether <see cref="TargetName"/> returns a barycentre rather than a body centre for this body.</summary>
    /// <remarks>
    /// True for every planet. Exposed so a residual table can state its basis mechanically instead of by hand-written
    /// prose, and so a future switch to body-centre segments has one place to flip.
    /// </remarks>
    public static bool RequestsBarycentre(CelestialBody body) => body is
        CelestialBody.Mercury or CelestialBody.Venus or CelestialBody.Mars or
        CelestialBody.Jupiter or CelestialBody.Saturn;

    /// <summary>
    /// The observer the position is measured from. Geocentric is <c>EARTH</c> (Earth's centre), matching
    /// Horizons `CENTER=500@399`; heliocentric is the Sun's centre.
    /// </summary>
    /// <remarks>
    /// Topocentric needs a per-observer body string from `sitelb_c`, which this provider does not yet bind.
    /// It throws rather than silently degrading to geocentric - a topocentric request answered geocentrically
    /// is off by the Earth's radius, up to ~1 degree of lunar parallax, and would look like a numerics bug.
    /// </remarks>
    public static string ObserverName(PositionCenter center) => center switch
    {
        PositionCenter.Geocentric => "EARTH",
        PositionCenter.Heliocentric => "SUN",
        PositionCenter.Topocentric => throw new AstronomyNotSupportedException(
            "Topocentric SPICE observation requires a site body; the observer site binding is not present."),
        _ => throw new AstronomyNotSupportedException($"Centre '{center}' has no SPICE observer mapping.")
    };

    /// <summary>
    /// The <c>abcorr</c> string. Geometric is <c>NONE</c>; apparent is <c>LT+S</c> (light-time + stellar
    /// aberration), which is the combination Horizons OBSERVER tables already apply.
    /// </summary>
    /// <remarks>
    /// These are the only two permitted values. There is no third option such as `LT` alone: aberration without
    /// light-time, or light-time without aberration, matches neither reference nor geometric definition and
    /// would produce a residual that belongs to neither class in the conventions document.
    /// </remarks>
    public static string AberrationCorrection(PositionConvention convention) => convention switch
    {
        PositionConvention.Geometric => "NONE",
        PositionConvention.Apparent => "LT+S",
        _ => throw new AstronomyNotSupportedException($"Convention '{convention}' has no SPICE abcorr mapping.")
    };

    /// <summary>
    /// Frame for <c>spkezr_c</c>. Always <c>J2000</c>, never <c>ECLIPJ2000</c>: the ecliptic-of-date transform is
    /// applied afterwards in managed code so the frame stage stays isolated and attributable.
    /// </summary>
    public const string Frame = "J2000";

    /// <summary>
    /// Ephemeris seconds past J2000 TDB, from a UTC Julian Day, using the caller-supplied Tt conversion seam.
    /// </summary>
    /// <remarks>
    /// <para>
    /// The chain is UTC -> TT (via the seam, which is the only place UT becomes TT in this codebase) -> TDB -> ET.
    /// Time-scales live in the Coordinates assembly and this provider references Core only, so the TT conversion
    /// must arrive as a seam rather than a static call. That is not a limitation to work around: it is the same
    /// seam the reference generator uses, so the engine and its reference cannot disagree about time.
    /// </para>
    /// <para>
    /// TT -> TDB uses the leading periodic term (max ~1.7 ms ~= 0.00002 arcsec of planetary motion). TDB -> ET is
    /// a units change (seconds since J2000 TDB), not a scale change. See conventions section 3.
    /// </para>
    /// </remarks>
    public static double EphemerisSeconds(UtInstant time, TtConversionSeam seam)
    {
        ArgumentNullException.ThrowIfNull(seam);
        if (!double.IsFinite(time.JulianDay))
            throw new ArgumentOutOfRangeException(nameof(time), "Julian Day must be finite.");

        var jdTt = time.ToTerrestrialTime(seam).JulianDay;
        var jdTdb = jdTt + (TdbMinusTtSeconds(jdTt) / 86400.0);
        return (jdTdb - 2451545.0) * 86400.0;
    }

    /// <summary>TDB - TT in seconds: leading periodic term of the standard series.</summary>
    /// <remarks>
    /// The same formula as <c>TimeScales.TdbMinusTtSeconds</c>, restated here because this assembly cannot reference
    /// Coordinates. It is a published closed form, not a tunable: the constants are the series' own and must not be
    /// adjusted to make a residual smaller.
    /// </remarks>
    /// <summary>IAU 2012 astronomical unit in kilometres. A scale factor for distance output, not a tunable.</summary>
    public const double AstronomicalUnitKm = 149597870.7;

    public static double TdbMinusTtSeconds(double julianDayTt)
    {
        var g = (357.53 + (0.9856003 * (julianDayTt - 2451545.0))) * Math.PI / 180.0;
        return 0.001657 * Math.Sin(g) + (0.000022 * Math.Sin(2.0 * g));
    }

    /// <summary>
    /// J2000 ecliptic-of-J2000 longitude and latitude from a J2000 inertial Cartesian state.
    /// </summary>
    /// <remarks>
    /// <c>spkezr_c</c> returns ICRF/J2000 equatorial Cartesian; rotating to the J2000 ecliptic is a fixed rotation by
    /// the J2000 mean obliquity. Precession to the ecliptic OF DATE is applied separately so the frame stage stays
    /// attributable - folding both into one function is how a frame error becomes indistinguishable from a model error.
    /// </remarks>
    public const double J2000MeanObliquityDegrees = 23.439291111;

    /// <summary>Converts a J2000 equatorial Cartesian state to J2000 ecliptic longitude/latitude in degrees.</summary>
    public static (double LongitudeDegrees, double LatitudeDegrees) ToJ2000Ecliptic(
        double x, double y, double z)
    {
        var eps = J2000MeanObliquityDegrees * Math.PI / 180.0;
        var yEcl = (y * Math.Cos(eps)) + (z * Math.Sin(eps));
        var zEcl = (-y * Math.Sin(eps)) + (z * Math.Cos(eps));
        var lon = Math.Atan2(yEcl, x) * 180.0 / Math.PI;
        if (lon < 0) lon += 360.0;
        var lat = Math.Atan2(zEcl, Math.Sqrt((x * x) + (yEcl * yEcl))) * 180.0 / Math.PI;
        return (lon, lat);
    }

    /// <summary>
    /// Precession in ecliptic longitude, J2000 -> date, in arcseconds. t is Julian centuries of TT from J2000.
    /// </summary>
    /// <remarks>
    /// <code>p = 5029.0966" t + 1.11113" t^2 - 0.000006" t^3</code>. Identical to
    /// <c>EclipticOfDate.PrecessionArcseconds</c>; duplicated only because this assembly cannot reference Coordinates.
    /// A divergence between the two would be a defect, and a test pins them equal.
    /// </remarks>
    public static double PrecessionArcseconds(double julianDayTt)
    {
        var t = (julianDayTt - 2451545.0) / 36525.0;
        return (5029.0966 * t) + (1.11113 * t * t) - (0.000006 * t * t * t);
    }

    /// <summary>
    /// Nutation in longitude (Δψ) in degrees, IAU 1980 leading terms.
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>Why this exists (api#282).</b> The Horizons fixture is <c>ObsEcLon</c> — <b>apparent</b> ecliptic-of-date,
    /// which includes nutation. This provider applied precession but not nutation, so it was comparing a
    /// nutation-free longitude against a nutation-included reference. The gap is ±17″ in longitude, oscillating with an
    /// ~18.6-year period, which is exactly the signed residual pattern measured across the seven epochs
    /// (−16.5″ → +14.0″ → back, same phase for all five planets).
    /// </para>
    /// <para>
    /// <c>PrecessionNutation.Nutation</c> in the Coordinates assembly is the same series; duplicated here for the same
    /// reason as <see cref="PrecessionArcseconds"/> — this assembly cannot reference Coordinates — and a test pins the
    /// two equal, because a divergence would be the defect this duplication risks.
    /// </para>
    /// </remarks>
    public static double NutationInLongitudeDegrees(double julianDayTt)
    {
        var t = (julianDayTt - 2451545.0) / 36525.0;
        var d = ToRadians(297.85036 + (445267.111480 * t) - (0.0019142 * t * t) + (t * t * t / 189474.0));
        var m = ToRadians(357.52772 + (35999.050340 * t) - (0.0001603 * t * t) - (t * t * t / 300000.0));
        var mp = ToRadians(134.96298 + (477198.867398 * t) + (0.0086972 * t * t) + (t * t * t / 56250.0));
        var f = ToRadians(93.27191 + (483202.017538 * t) - (0.0036825 * t * t) + (t * t * t / 327270.0));
        var omega = ToRadians(125.04452 - (1934.136261 * t) + (0.0020708 * t * t) + (t * t * t / 450000.0));

        var arcseconds = 0.0;
        foreach (var (multipliers, sine, sineT) in NutationLongitudeTerms)
        {
            var argument = (multipliers[0] * d) + (multipliers[1] * m) + (multipliers[2] * mp)
                           + (multipliers[3] * f) + (multipliers[4] * omega);
            arcseconds += (sine + (sineT * t)) * Math.Sin(argument);
        }

        // Coefficients are in units of 0.0001 arcsecond.
        return arcseconds / 10000.0 / 3600.0;
    }

    private static double ToRadians(double degrees) => degrees * (Math.PI / 180.0);

    /// <summary>
    /// IAU 1980 nutation in longitude, the 31 largest terms: multipliers for D, M, Mp, F, Ω and the sine coefficient
    /// with its T rate (units 0.0001 arcsecond). Obliquity coefficients are omitted — this assembly needs Δψ only,
    /// and carrying an unused column would be a second thing to keep in step with the Coordinates copy.
    /// </summary>
    private static readonly (double[] Multipliers, double Sine, double SineT)[] NutationLongitudeTerms =
    [
        ([0, 0, 0, 0, 1], -171996, -174.2),
        ([-2, 0, 0, 2, 2], -13187, -1.6),
        ([0, 0, 0, 2, 2], -2274, -0.2),
        ([0, 0, 0, 0, 2], 2062, 0.2),
        ([0, 1, 0, 0, 0], 1426, -3.4),
        ([0, 0, 1, 0, 0], 712, 0.1),
        ([-2, 1, 0, 2, 2], -517, 1.2),
        ([0, 0, 0, 2, 1], -386, -0.4),
        ([0, 0, 1, 2, 2], -301, 0.0),
        ([-2, -1, 0, 2, 2], 217, -0.5),
        ([-2, 0, 1, 0, 0], -158, 0.0),
        ([-2, 0, 0, 2, 1], 129, 0.1),
        ([0, 0, -1, 2, 2], 123, 0.0),
        ([2, 0, 0, 0, 0], 63, 0.0),
        ([0, 0, 1, 0, 1], 63, 0.1),
        ([2, 0, -1, 2, 2], -59, 0.0),
        ([0, 0, -1, 0, 1], -58, -0.1),
        ([0, 0, 1, 2, 1], -51, 0.0),
        ([-2, 0, 2, 0, 0], 48, 0.0),
        ([0, 0, -2, 2, 1], 46, 0.0),
        ([2, 0, 0, 2, 2], -38, 0.0),
        ([0, 0, 2, 2, 2], -31, 0.0),
        ([0, 0, 2, 0, 0], 29, 0.0),
        ([-2, 0, 1, 2, 2], 29, 0.0),
        ([0, 0, 0, 2, 0], 26, 0.0),
        ([-2, 0, 0, 2, 0], -22, 0.0),
        ([0, 0, -1, 2, 1], 21, 0.0),
        ([0, 2, 0, 0, 0], 17, -0.1),
        ([2, 0, -1, 0, 1], 16, 0.0),
        ([-2, 2, 0, 2, 2], -16, 0.1),
        ([0, 1, 0, 0, 1], -15, 0.0),
    ];
}
