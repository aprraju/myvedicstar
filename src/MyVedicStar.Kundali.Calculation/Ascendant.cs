using Coordinates = MyVedicStar.Astronomy.Coordinates;

namespace MyVedicStar.Kundali.Calculation;

/// <summary>
/// One independent reference value for the tropical ascendant at an instant and place.
/// </summary>
/// <remarks>
/// The reference is tropical on purpose: it validates the ascendant geometry (sidereal time, obliquity, the ascendant
/// formula) and nothing else. The ayanamsa is the profile's own convention and is applied after the gate, the same way
/// the Sun and Moon are made sidereal, so a reference never silently fixes one ayanamsa definition.
/// </remarks>
/// <param name="JulianDayUt">Instant, Julian Day UT.</param>
/// <param name="LatitudeDegrees">Geographic latitude, north positive.</param>
/// <param name="LongitudeDegrees">Geographic longitude, east positive.</param>
/// <param name="TropicalAscendantDegrees">The published tropical ascendant, ecliptic of date.</param>
/// <param name="ToleranceArcseconds">The budget the engine must meet for this case.</param>
/// <param name="Source">Provenance, so the value can be re-derived by anyone.</param>
public sealed record AscendantReference(
    double JulianDayUt,
    double LatitudeDegrees,
    double LongitudeDegrees,
    double TropicalAscendantDegrees,
    double ToleranceArcseconds,
    string Source);

/// <summary>
/// The outcome of checking the engine against the ascendant reference set. Computed once per engine, not per request.
/// </summary>
/// <param name="Validated">True only when there is at least one reference and every one is reproduced within its
/// tolerance. An empty set is not validated: nothing has been proven.</param>
/// <param name="ReferenceCount">How many references were checked.</param>
/// <param name="WorstResidualArcseconds">The largest absolute difference found, or null with no references.</param>
/// <param name="ToleranceArcseconds">The tightest tolerance in the set, or null with no references.</param>
/// <param name="MaximumAbsoluteLatitude">The highest |latitude| the references cover. A birth place beyond it is not
/// covered by the proof and its ascendant is withheld.</param>
public sealed record AscendantValidation(
    bool Validated,
    int ReferenceCount,
    double? WorstResidualArcseconds,
    double? ToleranceArcseconds,
    double MaximumAbsoluteLatitude)
{
    /// <summary>The state with no references checked in: nothing is published.</summary>
    public static AscendantValidation None { get; } = new(false, 0, null, null, 0);

    /// <summary>True when a birth latitude lies inside the band the references prove.</summary>
    public bool Covers(double latitudeDegrees) =>
        Validated && Math.Abs(latitudeDegrees) <= Math.Min(MaximumAbsoluteLatitude, AscendantCalculator.PolarLimitDegrees);
}

/// <summary>
/// The tropical ascendant (the ecliptic point rising on the eastern horizon) for an instant and a place.
/// </summary>
/// <remarks>
/// <para><b>Method.</b> Apparent local sidereal time = Greenwich mean sidereal time (IAU 1982) + east longitude + the
/// equation of the equinoxes (nutation in longitude times the cosine of the true obliquity). With RAMC that local
/// sidereal time, ε the true obliquity of date and φ the latitude, the ascendant is
/// <c>atan2(cos RAMC, −(sin RAMC · cos ε + tan φ · sin ε))</c> - the standard formula (Meeus, Astronomical Algorithms
/// 2nd ed., ch. 14; the same expression <c>HouseGeometry.AscendantLongitude</c> uses in the astronomy package).</para>
/// <para><b>Why not call <c>HouseGeometry.AscendantLongitude</c> directly.</b> It uses <i>mean</i> sidereal time. The
/// equation of the equinoxes it leaves out is up to about 1.1 seconds of time (≈17″ of RAMC), which moved the ascendant
/// by up to 21″ against the reference set; the apparent form reproduces it to well under one arcsecond. Every primitive
/// here (sidereal time, nutation, obliquity, ΔT) is the astronomy package's own.</para>
/// <para>Geocentric, no refraction: the convention <c>GeocentricTrueSidereal</c> the capability report states.</para>
/// </remarks>
public static class AscendantCalculator
{
    /// <summary>
    /// Beyond the polar circles the ecliptic can coincide with the horizon and the ascendant stops being a continuous,
    /// well-defined point. No reference covers that band, so it is never published there.
    /// </summary>
    public const double PolarLimitDegrees = 66.0;

    /// <summary>Tropical ascendant longitude in degrees [0, 360).</summary>
    public static double TropicalLongitude(double julianDayUt, double latitudeDegrees, double longitudeDegrees)
    {
        var julianDayTt = Coordinates.TimeScales.UtToTt(julianDayUt);
        var (nutationInLongitude, _) = Coordinates.PrecessionNutation.Nutation(julianDayTt);
        var trueObliquity = Coordinates.PrecessionNutation.TrueObliquityDegrees(julianDayTt);

        var meanLocal = Coordinates.SiderealTime.LocalMeanSiderealTimeDegrees(
            new MyVedicStar.Astronomy.Core.JulianDayUt(julianDayUt), longitudeDegrees);
        var equationOfEquinoxes = nutationInLongitude * Math.Cos(ToRadians(trueObliquity));
        var ramc = ToRadians(meanLocal + equationOfEquinoxes);

        var epsilon = ToRadians(trueObliquity);
        var latitude = ToRadians(latitudeDegrees);
        var y = Math.Cos(ramc);
        var x = -((Math.Sin(ramc) * Math.Cos(epsilon)) + (Math.Tan(latitude) * Math.Sin(epsilon)));
        return KundaliEngine.Normalize(Math.Atan2(y, x) * (180.0 / Math.PI));
    }

    /// <summary>
    /// Checks the calculator against every reference. The gate is all-or-nothing: one reference outside its tolerance
    /// means the method is not proven, so nothing is published.
    /// </summary>
    public static AscendantValidation Validate(IReadOnlyList<AscendantReference> references)
    {
        ArgumentNullException.ThrowIfNull(references);
        if (references.Count == 0)
            return AscendantValidation.None;

        var worst = 0.0;
        var passed = true;
        foreach (var reference in references)
        {
            var residual = ResidualArcseconds(reference);
            worst = Math.Max(worst, residual);
            passed &= residual <= reference.ToleranceArcseconds;
        }

        return new AscendantValidation(passed, references.Count, worst,
            references.Min(reference => reference.ToleranceArcseconds),
            references.Max(reference => Math.Abs(reference.LatitudeDegrees)));
    }

    /// <summary>Absolute difference from one reference, in arcseconds, measured the short way round the circle.</summary>
    public static double ResidualArcseconds(AscendantReference reference)
    {
        ArgumentNullException.ThrowIfNull(reference);
        var computed = TropicalLongitude(reference.JulianDayUt, reference.LatitudeDegrees, reference.LongitudeDegrees);
        var difference = KundaliEngine.Normalize(computed - reference.TropicalAscendantDegrees + 180.0) - 180.0;
        return Math.Abs(difference) * 3600.0;
    }

    private static double ToRadians(double degrees) => degrees * (Math.PI / 180.0);
}
