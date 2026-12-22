using MyVedicStar.Astronomy.Calculation;
using MyVedicStar.VedicProfiles.Shared;
using NodaTime;
using Coordinates = MyVedicStar.Astronomy.Coordinates;

namespace MyVedicStar.Kundali.Calculation;

/// <summary>
/// Everything Shadbala and Bhava Bala need about one chart, as plain values.
/// </summary>
/// <param name="LongitudeByPlanet">Sidereal longitudes of the seven scored planets.</param>
/// <param name="AscendantLongitude">The published sidereal ascendant, or null while it is withheld. Dig Bala, the
/// Kendradi part of Sthana Bala and the whole of Bhava Bala depend on it and are withheld with it.</param>
/// <param name="Moment">The birth moment's astronomical frame, or null when the birth time is not exact. Kala Bala and
/// Chesta Bala depend on it and are withheld with it.</param>
/// <param name="AscendantWithheldReason">Why the ascendant is absent, echoed onto everything that depends on it so
/// the dependent gaps carry the real cause rather than a generic one.</param>
/// <param name="MidheavenLongitude">Optional sidereal midheaven. When given, house cusps follow Sripati (quadrant
/// trisection between ascendant and midheaven, B.V. Raman's convention); when null - the production default - cusps
/// are equal houses measured from the ascendant degree, which keeps house n in the same sign as the owner-approved
/// whole-sign house n. Exposed so the published worked example can be reproduced under its own convention.</param>
public sealed record ShadbalaChart(
    IReadOnlyDictionary<string, double> LongitudeByPlanet,
    double? AscendantLongitude,
    ShadbalaMoment? Moment,
    string? AscendantWithheldReason = null,
    double? MidheavenLongitude = null);

/// <summary>The birth moment as Kala and Chesta Bala need it.</summary>
/// <param name="JulianDayUt">Birth instant, Julian Day UT.</param>
/// <param name="AyanamsaDegrees">Ayanamsa at the birth instant; adds back to a sidereal longitude to give the sayana
/// (tropical) longitude the declination and the mean motions are measured in.</param>
/// <param name="SunHourAngleDegrees">Apparent hour angle of the Sun at birth, (-180, 180]; 0 is apparent noon and
/// +/-180 apparent midnight. Natonnata Bala is measured from it (BPHS 27.8: "apparent birth time").</param>
/// <param name="Day">The Vedic day (sunrise to sunrise) containing the birth, or null where the Sun does not rise or
/// set on that date at the birth latitude.</param>
public sealed record ShadbalaMoment(
    double JulianDayUt,
    double AyanamsaDegrees,
    double SunHourAngleDegrees,
    ShadbalaDay? Day);

/// <summary>One Vedic day: from the sunrise on <see cref="CivilDate"/> to the next sunrise.</summary>
/// <param name="CivilDate">The civil date whose sunrise opens the Vedic day. A birth before sunrise belongs to the
/// previous date's day, which is why this is not simply the birth's local date.</param>
public sealed record ShadbalaDay(
    DateOnly CivilDate,
    double SunriseJulianDayUt,
    double SunsetJulianDayUt,
    double NextSunriseJulianDayUt);

/// <summary>
/// Builds <see cref="ShadbalaMoment"/> from a birth request with the astronomy package's own ports: the Sun's apparent
/// right ascension, apparent sidereal time, sunrise/sunset and the ayanamsa. Pure computation, no I/O.
/// </summary>
public static class ShadbalaMomentCalculator
{
    /// <summary>
    /// Sunrise convention for Tribhaga and Hora Bala: centre of the disc on the geometric horizon, no refraction - the
    /// Surya Siddhanta definition the traditional (Hindu) almanacs use.
    /// </summary>
    public const SunriseDefinition Sunrise = SunriseDefinition.DiscCentreWithoutRefraction;

    /// <summary>The moment for an exact birth time, or null when the time is not exact.</summary>
    public static ShadbalaMoment? For(KundaliCalculationRequest request, IEphemeris ephemeris,
        ISunEventCalculator sunEvents, IAyanamsa ayanamsa)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(ephemeris);
        ArgumentNullException.ThrowIfNull(sunEvents);
        ArgumentNullException.ThrowIfNull(ayanamsa);

        if (request.BirthTimeMode != BirthTimeMode.Known || !request.BirthTime.HasValue)
            return null;

        var instant = KundaliEngine.ResolveBirthInstant(request);
        var julianDayUt = JulianDay.FromInstant(instant);
        var longitude = (double)request.Longitude;

        var hourAngle = Normalize180(ApparentLocalSiderealDegrees(julianDayUt, longitude)
                                     - ephemeris.GetSunEquatorial(julianDayUt).RightAscension);

        return new ShadbalaMoment(julianDayUt, ayanamsa.GetDegrees(julianDayUt), hourAngle,
            VedicDay(instant, request, sunEvents));
    }

    /// <summary>The sunrise-to-sunrise day containing the instant, or null where the Sun does not rise or set.</summary>
    private static ShadbalaDay? VedicDay(Instant birth, KundaliCalculationRequest request,
        ISunEventCalculator sunEvents)
    {
        var zone = DateTimeZoneProviders.Tzdb[request.TimezoneId];
        var location = new GeoCoordinate((double)request.Latitude, (double)request.Longitude);

        try
        {
            var date = birth.InZone(zone).Date;
            if (birth < sunEvents.CalculateSunrise(date, location, zone, Sunrise))
                date = date.PlusDays(-1);

            var sunrise = sunEvents.CalculateSunrise(date, location, zone, Sunrise);
            var sunset = sunEvents.CalculateSunset(date, location, zone, Sunrise);
            var nextSunrise = sunEvents.CalculateSunrise(date.PlusDays(1), location, zone, Sunrise);

            // A sunset outside its own day means the solver found an event of a neighbouring day (high latitudes);
            // the day/night thirds would then be meaningless, so the frame is withheld rather than guessed.
            if (sunset <= sunrise || nextSunrise <= sunset || birth < sunrise || birth >= nextSunrise)
                return null;

            return new ShadbalaDay(new DateOnly(date.Year, date.Month, date.Day), JulianDay.FromInstant(sunrise),
                JulianDay.FromInstant(sunset), JulianDay.FromInstant(nextSunrise));
        }
        catch (SunEventNotFoundException)
        {
            return null;
        }
    }

    /// <summary>Apparent local sidereal time in degrees: mean sidereal time plus the equation of the equinoxes.</summary>
    internal static double ApparentLocalSiderealDegrees(double julianDayUt, double longitudeDegrees)
    {
        var julianDayTt = Coordinates.TimeScales.UtToTt(julianDayUt);
        var (nutationInLongitude, _) = Coordinates.PrecessionNutation.Nutation(julianDayTt);
        var trueObliquity = Coordinates.PrecessionNutation.TrueObliquityDegrees(julianDayTt);
        var meanLocal = Coordinates.SiderealTime.LocalMeanSiderealTimeDegrees(
            new MyVedicStar.Astronomy.Core.JulianDayUt(julianDayUt), longitudeDegrees);
        return meanLocal + (nutationInLongitude * Math.Cos(trueObliquity * Math.PI / 180.0));
    }

    private static double Normalize180(double degrees)
    {
        var wrapped = KundaliEngine.Normalize(degrees);
        return wrapped > 180.0 ? wrapped - 360.0 : wrapped;
    }
}
