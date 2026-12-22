using MyVedicStar.Astronomy.Calculation;
using MyVedicStar.Astronomy.Core;
using MyVedicStar.VedicProfiles.Shared;
using NodaTime;

namespace MyVedicStar.Kundali.Calculation;

/// <summary>The KP ruling-planet frame at one instant: the sidereal (KP) Moon, the ascendant when the latitude is inside
/// the validated band, and the Vedic weekday.</summary>
public sealed record KpRulingResult(double? Ascendant, KpLords? AscendantLords, double Moon, KpLords MoonLords,
    string? DayLord);

/// <summary>
/// Casts KP charts from the engine's published Lahiri grahas. Pure: the astronomy ports and the ascendant gate are
/// supplied, nothing is read from a clock or a store.
/// </summary>
/// <remarks>
/// A Lahiri longitude becomes a KP one by adding (Lahiri − KP) at the same instant - both are mean ayanamsas, so the
/// conversion is exact and the planets keep whatever accuracy the graha gate published them with. Cusps are Placidus
/// (<see cref="Placidus"/>) minus the KP ayanamsa.
/// </remarks>
public sealed class KpEngine(IEphemeris ephemeris, IAyanamsa lahiri, ISunEventCalculator sunEvents,
    AscendantValidation ascendantGate)
{
    /// <summary>The KP chart for an exact birth. Callers check the gate (exact time, published ascendant, nine
    /// grahas) before calling.</summary>
    public KpChart Cast(KundaliCalculationRequest request,
        IReadOnlyList<(string Graha, double LahiriLongitude, bool? Retrograde)> grahas)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(grahas);
        if (request.BirthTimeMode != BirthTimeMode.Known || request.BirthTime is null)
            throw new ArgumentException("A KP chart needs an exact birth time.", nameof(request));

        var julianDayUt = JulianDay.FromInstant(KundaliEngine.ResolveBirthInstant(request));
        var kp = KpAyanamsa.Degrees(julianDayUt);
        var shift = lahiri.GetDegrees(julianDayUt) - kp;

        var cusps = Placidus.TropicalCusps(julianDayUt, (double)request.Latitude, (double)request.Longitude)
            .Select(cusp => KundaliEngine.Normalize(cusp - kp))
            .ToArray();
        var planets = grahas
            .Select(graha => (graha.Graha, KundaliEngine.Normalize(graha.LahiriLongitude + shift), graha.Retrograde))
            .ToArray();
        return KpChartBuilder.Build(kp, cusps, planets);
    }

    /// <summary>Ruling planets at an instant for a place. The ascendant is null outside the validated latitude band;
    /// the day lord is null where the Sun does not rise or set that day.</summary>
    public KpRulingResult Ruling(DateTimeOffset at, double latitude, double longitude, string timezoneId)
    {
        var instant = Instant.FromDateTimeOffset(at);
        var julianDayUt = JulianDay.FromInstant(instant);
        var kp = KpAyanamsa.Degrees(julianDayUt);

        var moon = KundaliEngine.Normalize(ephemeris.GetMoonLongitude(julianDayUt) - kp);
        double? ascendant = ascendantGate.Covers(latitude)
            ? KundaliEngine.Normalize(AscendantCalculator.TropicalLongitude(julianDayUt, latitude, longitude) - kp)
            : null;
        var weekday = VedicWeekday(instant, latitude, longitude, timezoneId);
        var dayLord = weekday is { } day ? KpRulingPlanetsCalculator.WeekdayLords[(int)day] : null;

        return new KpRulingResult(ascendant, ascendant is { } lagna ? KpSubLordTable.LordsOf(lagna) : null, moon,
            KpSubLordTable.LordsOf(moon), dayLord);
    }

    /// <summary>The weekday of the Vedic day (sunrise to sunrise) containing the instant: before the local sunrise it
    /// is still the previous day. Null where the Sun does not rise that day.</summary>
    private DayOfWeek? VedicWeekday(Instant instant, double latitude, double longitude, string timezoneId)
    {
        var zone = DateTimeZoneProviders.Tzdb[timezoneId];
        var location = new GeoCoordinate(latitude, longitude);
        try
        {
            var date = instant.InZone(zone).Date;
            if (instant < sunEvents.CalculateSunrise(date, location, zone, ShadbalaMomentCalculator.Sunrise))
                date = date.PlusDays(-1);
            return date.DayOfWeek switch
            {
                IsoDayOfWeek.Monday => DayOfWeek.Monday,
                IsoDayOfWeek.Tuesday => DayOfWeek.Tuesday,
                IsoDayOfWeek.Wednesday => DayOfWeek.Wednesday,
                IsoDayOfWeek.Thursday => DayOfWeek.Thursday,
                IsoDayOfWeek.Friday => DayOfWeek.Friday,
                IsoDayOfWeek.Saturday => DayOfWeek.Saturday,
                _ => DayOfWeek.Sunday,
            };
        }
        catch (SunEventNotFoundException)
        {
            return null;
        }
    }
}
