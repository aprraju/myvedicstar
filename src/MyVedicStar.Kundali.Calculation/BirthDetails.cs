using MyVedicStar.Astronomy.Calculation;
using MyVedicStar.VedicProfiles.Shared;
using NodaTime;
using Coordinates = MyVedicStar.Astronomy.Coordinates;

namespace MyVedicStar.Kundali.Calculation;

/// <summary>
/// The "basic details" of a birth: the civil and local-mean time of the moment, the Panchang limbs in force at it
/// (tithi, paksha, yoga, karana, vara), the sunrise frame that dates it in ghati-pala (Ishtkaal), and the
/// astronomical constants it was cast with (Julian day, ayanamsa, obliquity, sidereal time).
/// </summary>
/// <remarks>
/// <para><b>Definitions.</b> Tithi = Moon-Sun elongation / 12 degrees, Karana = elongation / 6 degrees, Yoga =
/// (sidereal Sun + sidereal Moon) / 13 deg 20 min - the same astronomical definitions the MyVedicDay Panchang uses
/// (MyVedicDay.Panchang.Calculation.PanchangElementCalculator), so a birth Panchang and a daily Panchang cannot disagree.
/// The ayanamsa cancels in the elongation, so tithi and karana are frame-free.</para>
/// <para><b>Sunrise.</b> Upper limb on the horizon with standard refraction - the Drik convention that MyVedicDay's
/// default tradition uses. The Hindu weekday (vara) runs sunrise to sunrise (Surya Siddhanta 12.78 / BPHS 3.47 lords
/// the day from sunrise), so a birth before sunrise belongs to the previous vara.</para>
/// <para><b>Time units.</b> 1 ghati = 24 minutes, 1 pala (vighati) = 24 seconds: 60 ghati to the day.</para>
/// <para>Pure: plain values in, plain values out; the astronomy ports are the caller's.</para>
/// </remarks>
public static class BirthDetails
{
    /// <summary>Identifies these rules. A change to any definition here is a version bump.</summary>
    public const string RulesVersion = "basic-details-1";

    /// <summary>The sunrise convention, stated in the response.</summary>
    public const SunriseDefinition Sunrise = SunriseDefinition.UpperLimbWithRefraction;

    /// <summary>Human-readable form of <see cref="Sunrise"/>.</summary>
    public const string SunriseConvention = "upper-limb-with-refraction";

    private const double TithiSpan = 12.0;
    private const double KaranaSpan = 6.0;
    private const double YogaSpan = 360.0 / 27.0;
    private const double MinutesPerGhati = 24.0;

    /// <summary>The 15 tithi names of a paksha; the 15th is Purnima in Shukla and Amavasya in Krishna.</summary>
    public static readonly IReadOnlyList<string> TithiNames =
    [
        "Pratipada", "Dwitiya", "Tritiya", "Chaturthi", "Panchami", "Shashthi", "Saptami", "Ashtami", "Navami",
        "Dashami", "Ekadashi", "Dwadashi", "Trayodashi", "Chaturdashi", "Purnima"
    ];

    /// <summary>The 27 nitya yogas from Vishkambha.</summary>
    public static readonly IReadOnlyList<string> YogaNames =
    [
        "Vishkambha", "Priti", "Ayushman", "Saubhagya", "Shobhana", "Atiganda", "Sukarma", "Dhriti", "Shula",
        "Ganda", "Vriddhi", "Dhruva", "Vyaghata", "Harshana", "Vajra", "Siddhi", "Vyatipata", "Variyana", "Parigha",
        "Shiva", "Siddha", "Sadhya", "Shubha", "Shukla", "Brahma", "Indra", "Vaidhriti"
    ];

    private static readonly string[] MovableKaranas = ["Bava", "Balava", "Kaulava", "Taitila", "Gara", "Vanija", "Vishti"];

    /// <summary>Vara names, Sunday first (matching <see cref="DayOfWeek"/>).</summary>
    public static readonly IReadOnlyList<string> VaraNames =
        ["Ravivara", "Somavara", "Mangalavara", "Budhavara", "Guruvara", "Shukravara", "Shanivara"];

    /// <summary>Civil and local-mean time of the birth. Present whenever the birth time is exact.</summary>
    /// <param name="Utc">The birth instant in UTC.</param>
    /// <param name="ZoneOffsetMinutes">The civil zone's offset from UTC at the instant (DST included).</param>
    /// <param name="LocalMeanTimeCorrectionMinutes">Local mean time minus civil time: 4 minutes per degree of
    /// longitude, less the zone offset. Negative west of the zone meridian.</param>
    /// <param name="LocalMeanTime">Local mean time at the birth longitude, as a wall clock.</param>
    /// <param name="CivilWeekday">The civil weekday of the local birth date (midnight to midnight).</param>
    public sealed record TimeFacts(DateTimeOffset Utc, int ZoneOffsetMinutes, double LocalMeanTimeCorrectionMinutes,
        DateTime LocalMeanTime, DayOfWeek CivilWeekday);

    /// <summary>The Panchang at the birth moment.</summary>
    /// <param name="TithiNumber">1..30 (1-15 Shukla, 16-30 Krishna).</param>
    /// <param name="TithiElapsed">Fraction of the tithi already elapsed, 0..1.</param>
    /// <param name="Sunrise">Sunrise of the Vedic day containing the birth, null where the Sun does not rise.</param>
    /// <param name="IshtkaalGhati">Whole ghatis from sunrise to birth, null without a sunrise.</param>
    /// <param name="IshtkaalPala">Remaining palas (0..59), null without a sunrise.</param>
    public sealed record PanchangFacts(int TithiNumber, string Tithi, string Paksha, double TithiElapsed,
        int YogaNumber, string Yoga, int KaranaNumber, string Karana, string? Vara, DateTimeOffset? Sunrise,
        DateTimeOffset? Sunset, double? DayDurationMinutes, int? IshtkaalGhati, int? IshtkaalPala);

    /// <summary>The astronomical constants of the moment.</summary>
    /// <param name="LocalSiderealTimeDegrees">Apparent local sidereal time (mean plus the equation of the equinoxes).</param>
    public sealed record AstronomicalFacts(double JulianDayUt, double AyanamsaDegrees, double TrueObliquityDegrees,
        double LocalSiderealTimeDegrees, double SunTropicalLongitude, double MoonTropicalLongitude);

    /// <summary>Everything this type computes for one exact birth moment.</summary>
    public sealed record Result(TimeFacts Time, PanchangFacts Panchang, AstronomicalFacts Astronomy);

    /// <summary>The birth details for an exact birth time, or null when the time is not exact.</summary>
    public static Result? For(KundaliCalculationRequest request, IEphemeris ephemeris, ISunEventCalculator sunEvents,
        IAyanamsa ayanamsa)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(ephemeris);
        ArgumentNullException.ThrowIfNull(sunEvents);
        ArgumentNullException.ThrowIfNull(ayanamsa);

        if (request.BirthTimeMode != BirthTimeMode.Known || !request.BirthTime.HasValue)
            return null;

        var instant = KundaliEngine.ResolveBirthInstant(request);
        var julianDayUt = JulianDay.FromInstant(instant);
        var ayanamsaDegrees = ayanamsa.GetDegrees(julianDayUt);
        var sun = ephemeris.GetSunLongitude(julianDayUt);
        var moon = ephemeris.GetMoonLongitude(julianDayUt);

        var time = Time(instant, request);
        var day = VedicDay(instant, request, sunEvents);
        var panchang = Panchang(sun, moon, ayanamsaDegrees, day, instant);

        var julianDayTt = Coordinates.TimeScales.UtToTt(julianDayUt);
        var astronomy = new AstronomicalFacts(julianDayUt, ayanamsaDegrees,
            Coordinates.PrecessionNutation.TrueObliquityDegrees(julianDayTt),
            KundaliEngine.Normalize(ShadbalaMomentCalculator.ApparentLocalSiderealDegrees(julianDayUt,
                (double)request.Longitude)),
            sun, moon);

        return new Result(time, panchang, astronomy);
    }

    /// <summary>Civil offset, local mean time and its correction for an instant at a longitude.</summary>
    public static TimeFacts Time(Instant instant, KundaliCalculationRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);
        var zone = DateTimeZoneProviders.Tzdb[request.TimezoneId];
        var zoned = instant.InZone(zone);
        var offsetMinutes = (int)Math.Round(zoned.Offset.ToTimeSpan().TotalMinutes);
        var lmtOffsetMinutes = (double)request.Longitude * 4.0;
        var utc = instant.ToDateTimeOffset();
        var localMean = utc.UtcDateTime.AddMinutes(lmtOffsetMinutes);
        return new TimeFacts(utc, offsetMinutes, lmtOffsetMinutes - offsetMinutes,
            DateTime.SpecifyKind(localMean, DateTimeKind.Unspecified), (DayOfWeek)((int)zoned.DayOfWeek % 7));
    }

    /// <summary>Tithi number 1..30 for a Moon-Sun elongation in degrees.</summary>
    public static int TithiNumber(double elongation) =>
        ((int)Math.Floor(KundaliEngine.Normalize(elongation) / TithiSpan) % 30) + 1;

    /// <summary>Karana number 1..60 for a Moon-Sun elongation in degrees.</summary>
    public static int KaranaNumber(double elongation) =>
        ((int)Math.Floor(KundaliEngine.Normalize(elongation) / KaranaSpan) % 60) + 1;

    /// <summary>Yoga number 1..27 for the sum of the sidereal solar and lunar longitudes.</summary>
    public static int YogaNumber(double siderealSunPlusMoon) =>
        ((int)Math.Floor(KundaliEngine.Normalize(siderealSunPlusMoon) / YogaSpan) % 27) + 1;

    /// <summary>The tithi's name, the 30th being Amavasya.</summary>
    public static string TithiName(int number) => number == 30 ? "Amavasya" : TithiNames[(number - 1) % 15];

    /// <summary>Shukla for tithis 1-15, Krishna for 16-30.</summary>
    public static string PakshaOf(int tithiNumber) => tithiNumber <= 15 ? "Shukla" : "Krishna";

    /// <summary>
    /// Karana 1 is Kimstughna, 2-57 cycle the seven movable karanas from Bava, 58-60 are Shakuni, Chatushpada, Naga -
    /// the same mapping as MyVedicDay's Panchang.
    /// </summary>
    public static string KaranaName(int number) => number switch
    {
        1 => "Kimstughna",
        58 => "Shakuni",
        59 => "Chatushpada",
        60 => "Naga",
        _ => MovableKaranas[(number - 2) % 7],
    };

    /// <summary>Whole ghatis and remaining palas for a duration in minutes (60 ghati = 1 day).</summary>
    public static (int Ghati, int Pala) GhatiPala(double minutes)
    {
        var totalPalas = (int)Math.Floor((minutes / MinutesPerGhati * 60.0) + 1e-9);
        return (totalPalas / 60, totalPalas % 60);
    }

    private static PanchangFacts Panchang(double sunTropical, double moonTropical, double ayanamsaDegrees,
        (Instant Sunrise, Instant Sunset, DayOfWeek SunriseWeekday)? day, Instant birth)
    {
        var elongation = KundaliEngine.Normalize(moonTropical - sunTropical);
        var tithi = TithiNumber(elongation);
        var yoga = YogaNumber(sunTropical + moonTropical - (2 * ayanamsaDegrees));
        var karana = KaranaNumber(elongation);

        string? vara = null;
        DateTimeOffset? sunrise = null, sunset = null;
        double? dayMinutes = null;
        int? ghati = null, pala = null;
        if (day is { } frame)
        {
            sunrise = frame.Sunrise.ToDateTimeOffset();
            sunset = frame.Sunset.ToDateTimeOffset();
            dayMinutes = (frame.Sunset - frame.Sunrise).TotalMinutes;
            (ghati, pala) = GhatiPala((birth - frame.Sunrise).TotalMinutes);
            vara = VaraNames[(int)frame.SunriseWeekday];
        }

        return new PanchangFacts(tithi, TithiName(tithi), PakshaOf(tithi),
            (elongation - ((tithi - 1) * TithiSpan)) / TithiSpan,
            yoga, YogaNames[yoga - 1], karana, KaranaName(karana), vara, sunrise, sunset, dayMinutes, ghati, pala);
    }

    /// <summary>The sunrise and sunset of the Vedic day containing the instant, with the weekday of that sunrise, or
    /// null where the Sun does not rise or set there that day (polar latitudes).</summary>
    private static (Instant Sunrise, Instant Sunset, DayOfWeek SunriseWeekday)? VedicDay(Instant birth,
        KundaliCalculationRequest request, ISunEventCalculator sunEvents)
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
            if (sunset <= sunrise || birth < sunrise)
                return null;

            return (sunrise, sunset, (DayOfWeek)((int)date.DayOfWeek % 7));
        }
        catch (SunEventNotFoundException)
        {
            return null;
        }
    }
}
