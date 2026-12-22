using Coordinates = MyVedicStar.Astronomy.Coordinates;

namespace MyVedicStar.Kundali.Calculation;

/// <summary>
/// Placidus house cusps (the house system of the Krishnamurti Paddhati), tropical, ecliptic of date.
/// </summary>
/// <remarks>
/// <para><b>Method.</b> RAMC is the apparent local sidereal time and ε the true obliquity, exactly as
/// <see cref="AscendantCalculator"/> forms them, so cusp 1 is the published ascendant to the arcsecond. Cusp 10 is the
/// MC, <c>atan2(sin RAMC, cos RAMC · cos ε)</c>. The intermediate cusps are the ecliptic points whose hour angle is a
/// fixed fraction of their own semi-arc (Placidus' time trisection): cusps 11 and 12 lie at RAMC + ⅓ and ⅔ of the
/// diurnal semi-arc, cusps 2 and 3 at RAMC + 180° − ⅔ and ⅓ of the nocturnal semi-arc, each found by fixed-point
/// iteration on the point's own declination (the classical procedure; see e.g. the Swiss Ephemeris documentation,
/// "Placidus", §6.3). Cusps 4–9 are the opposite points.</para>
/// <para><b>Validation.</b> Checked against Swiss Ephemeris 2.10/3.02 <c>swetest -house…,P</c> output for eight
/// dates and places from 33.9° S to 59.9° N (KpReferenceTests); the worst residual is under one arcsecond.</para>
/// <para>Undefined inside the polar circles, where some ecliptic points never rise; callers apply the ascendant's
/// latitude gate (<see cref="AscendantCalculator.PolarLimitDegrees"/>) before calling.</para>
/// </remarks>
public static class Placidus
{
    private const int MaximumIterations = 100;
    private const double ConvergenceDegrees = 1e-9;

    /// <summary>The twelve tropical cusps, index 0 = cusp 1 (the ascendant), in degrees [0, 360).</summary>
    public static double[] TropicalCusps(double julianDayUt, double latitudeDegrees, double longitudeDegrees)
    {
        var (ramcDegrees, obliquityDegrees) = Frame(julianDayUt, longitudeDegrees);
        return CuspsFromRamc(ramcDegrees, obliquityDegrees, latitudeDegrees);
    }

    /// <summary>The cusps for an explicit RAMC and obliquity: the geometry alone, so it can be checked against a
    /// published table that states its own sidereal time.</summary>
    public static double[] CuspsFromRamc(double ramcDegrees, double obliquityDegrees, double latitudeDegrees)
    {
        if (Math.Abs(latitudeDegrees) >= AscendantCalculator.PolarLimitDegrees)
            throw new ArgumentOutOfRangeException(nameof(latitudeDegrees), latitudeDegrees,
                "Placidus cusps are not defined inside the polar circles.");

        var epsilon = ToRadians(obliquityDegrees);
        var phi = ToRadians(latitudeDegrees);
        var ramc = ToRadians(ramcDegrees);

        var cusps = new double[12];
        cusps[0] = Ascendant(ramc, epsilon, phi);
        cusps[9] = KundaliEngine.Normalize(ToDegrees(Math.Atan2(Math.Sin(ramc), Math.Cos(ramc) * Math.Cos(epsilon))));

        cusps[10] = Intermediate(ramcDegrees, 1.0 / 3.0, true, epsilon, phi);
        cusps[11] = Intermediate(ramcDegrees, 2.0 / 3.0, true, epsilon, phi);
        cusps[1] = Intermediate(ramcDegrees, 2.0 / 3.0, false, epsilon, phi);
        cusps[2] = Intermediate(ramcDegrees, 1.0 / 3.0, false, epsilon, phi);

        for (var house = 3; house < 9; house++)
            cusps[house] = KundaliEngine.Normalize(cusps[(house + 6) % 12] + 180.0);
        return cusps;
    }

    /// <summary>Apparent RAMC and true obliquity, in degrees - the frame <see cref="AscendantCalculator"/> uses.</summary>
    public static (double RamcDegrees, double ObliquityDegrees) Frame(double julianDayUt, double longitudeDegrees)
    {
        var julianDayTt = Coordinates.TimeScales.UtToTt(julianDayUt);
        var (nutationInLongitude, _) = Coordinates.PrecessionNutation.Nutation(julianDayTt);
        var trueObliquity = Coordinates.PrecessionNutation.TrueObliquityDegrees(julianDayTt);
        var meanLocal = Coordinates.SiderealTime.LocalMeanSiderealTimeDegrees(
            new MyVedicStar.Astronomy.Core.JulianDayUt(julianDayUt), longitudeDegrees);
        var equationOfEquinoxes = nutationInLongitude * Math.Cos(ToRadians(trueObliquity));
        return (KundaliEngine.Normalize(meanLocal + equationOfEquinoxes), trueObliquity);
    }

    private static double Ascendant(double ramc, double epsilon, double phi)
    {
        var y = Math.Cos(ramc);
        var x = -((Math.Sin(ramc) * Math.Cos(epsilon)) + (Math.Tan(phi) * Math.Sin(epsilon)));
        return KundaliEngine.Normalize(ToDegrees(Math.Atan2(y, x)));
    }

    /// <summary>
    /// One intermediate cusp. Above the horizon the right ascension is RAMC + f · DSA; below it RAMC + 180° − f · NSA,
    /// where DSA = 90° + AD, NSA = 90° − AD and AD = asin(tan φ · tan δ) is the ascensional difference of the cusp's own
    /// declination δ. The cusp is the ecliptic point with that right ascension; iterate until δ stops moving.
    /// </summary>
    private static double Intermediate(double ramcDegrees, double fraction, bool aboveHorizon, double epsilon,
        double phi)
    {
        // Start from the equal-RA division, which is within a few degrees of the answer at every non-polar latitude.
        var rightAscension = aboveHorizon ? ramcDegrees + (fraction * 90.0) : ramcDegrees + 180.0 - (fraction * 90.0);
        var longitude = EclipticFromRightAscension(rightAscension, epsilon);

        for (var iteration = 0; iteration < MaximumIterations; iteration++)
        {
            var declination = Math.Asin(Math.Sin(epsilon) * Math.Sin(ToRadians(longitude)));
            var product = Math.Clamp(Math.Tan(phi) * Math.Tan(declination), -1.0, 1.0);
            var ascensionalDifference = ToDegrees(Math.Asin(product));
            rightAscension = aboveHorizon
                ? ramcDegrees + (fraction * (90.0 + ascensionalDifference))
                : ramcDegrees + 180.0 - (fraction * (90.0 - ascensionalDifference));

            var next = EclipticFromRightAscension(rightAscension, epsilon);
            var moved = Math.Abs(KundaliEngine.Normalize(next - longitude + 180.0) - 180.0);
            longitude = next;
            if (moved < ConvergenceDegrees)
                break;
        }

        return longitude;
    }

    /// <summary>The ecliptic longitude of the point on the ecliptic with the given right ascension.</summary>
    private static double EclipticFromRightAscension(double rightAscensionDegrees, double epsilon)
    {
        var alpha = ToRadians(rightAscensionDegrees);
        return KundaliEngine.Normalize(ToDegrees(Math.Atan2(Math.Sin(alpha), Math.Cos(alpha) * Math.Cos(epsilon))));
    }

    private static double ToRadians(double degrees) => degrees * (Math.PI / 180.0);
    private static double ToDegrees(double radians) => radians * (180.0 / Math.PI);
}
