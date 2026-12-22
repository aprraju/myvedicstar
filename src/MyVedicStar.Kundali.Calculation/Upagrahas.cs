using MyVedicStar.Astronomy.Calculation;
using MyVedicStar.Astronomy.Core;
using MyVedicStar.VedicProfiles.Shared;
using NodaTime;

namespace MyVedicStar.Kundali.Calculation;

/// <summary>One upagraha and its sidereal longitude.</summary>
public sealed record Upagraha(string Name, double Longitude);

/// <summary>The upagrahas of one chart. <c>TimeBased</c> is empty when Gulika and Mandi cannot be cast (no published
/// ascendant, or no sunrise/sunset that day) and <c>TimeBasedWithheldReason</c> says why.</summary>
public sealed record UpagrahaSet(IReadOnlyList<Upagraha> SunBased, IReadOnlyList<Upagraha> TimeBased,
    string? TimeBasedWithheldReason);

/// <summary>
/// Upagrahas (BPHS ch. 3).
/// </summary>
/// <remarks>
/// <para><b>Sun-based</b> (BPHS 3.61-65): Dhuma = Sun + 133°20′; Vyatipata = 360° − Dhuma; Parivesha = Vyatipata + 180°;
/// Indrachapa = 360° − Parivesha; Upaketu = Indrachapa + 16°40′ (which is always Sun − 30°, a built-in check).</para>
/// <para><b>Gulika</b>: the day (sunrise to sunset) or night (sunset to next sunrise) is divided into eight equal parts.
/// By day the parts are ruled in weekday order from the day's own lord, by night from the lord of the fifth weekday from
/// it; the eighth part has no lord. Gulika is the ascendant rising at the <b>start</b> of Saturn's part (the convention
/// of Phaladeepika ch. 25 and most almanacs).</para>
/// <para><b>Mandi</b> (BPHS 3.70-73): the ascendant at a fixed ghati after sunrise for a day birth - Sunday 26, Monday 22,
/// Tuesday 18, Wednesday 14, Thursday 10, Friday 6, Saturday 2 - or after sunset for a night birth - Sunday 10, Monday 6,
/// Tuesday 2, Wednesday 26, Thursday 22, Friday 18, Saturday 14 - with the 30 ghatis scaled to the actual length of the
/// day or night.</para>
/// <para>The weekday is that of the Vedic day (sunrise to sunrise). Sunrise is the disc centre without refraction, as for
/// Shadbala. Ascendants are sidereal under the injected (Lahiri) ayanamsa, under the same latitude gate as the natal
/// ascendant.</para>
/// </remarks>
public sealed class UpagrahaCalculator(IAyanamsa ayanamsa, ISunEventCalculator sunEvents,
    AscendantValidation ascendantGate)
{
    private static readonly int[] MandiDayGhatis = [26, 22, 18, 14, 10, 6, 2];
    private static readonly int[] MandiNightGhatis = [10, 6, 2, 26, 22, 18, 14];

    /// <summary>The five Sun-based upagrahas from the sidereal Sun.</summary>
    public static IReadOnlyList<Upagraha> SunBased(double sun)
    {
        var dhuma = KundaliEngine.Normalize(sun + 133.0 + (20.0 / 60.0));
        var vyatipata = KundaliEngine.Normalize(360.0 - dhuma);
        var parivesha = KundaliEngine.Normalize(vyatipata + 180.0);
        var indrachapa = KundaliEngine.Normalize(360.0 - parivesha);
        var upaketu = KundaliEngine.Normalize(indrachapa + 16.0 + (40.0 / 60.0));
        return
        [
            new("Dhuma", dhuma), new("Vyatipata", vyatipata), new("Parivesha", parivesha),
            new("Indrachapa", indrachapa), new("Upaketu", upaketu),
        ];
    }

    /// <summary>All seven upagrahas for an exact birth. <paramref name="sun"/> is the published sidereal Sun.</summary>
    public UpagrahaSet Compute(KundaliCalculationRequest request, double sun)
    {
        ArgumentNullException.ThrowIfNull(request);
        var sunBased = SunBased(sun);
        if (request.BirthTimeMode != BirthTimeMode.Known || request.BirthTime is null)
            return new UpagrahaSet(sunBased, [], KundaliCalculationReasons.RequiresExactBirthTime);

        var latitude = (double)request.Latitude;
        if (!ascendantGate.Covers(latitude))
            return new UpagrahaSet(sunBased, [], KundaliCalculationReasons.UnvalidatedReference);

        var birth = KundaliEngine.ResolveBirthInstant(request);
        if (Frame(birth, request) is not { } frame)
            return new UpagrahaSet(sunBased, [], KundaliCalculationReasons.NoSunriseOrSunset);

        var (start, end) = frame.IsDay ? (frame.Sunrise, frame.Sunset) : (frame.Sunset, frame.NextSunrise);
        var length = end - start;
        var weekday = (int)frame.Weekday;

        // Saturn (index 6 in Sunday-first order) counted from the first lord of the half.
        var firstLord = frame.IsDay ? weekday : (weekday + 4) % 7;
        var saturnPart = ((6 - firstLord) + 7) % 7;
        var gulikaStart = start + (length * saturnPart / 8.0);

        var ghatis = frame.IsDay ? MandiDayGhatis[weekday] : MandiNightGhatis[weekday];
        var mandiStart = start + (length * ghatis / 30.0);

        return new UpagrahaSet(sunBased,
        [
            new("Gulika", AscendantAt(gulikaStart, request)),
            new("Mandi", AscendantAt(mandiStart, request)),
        ], null);
    }

    private double AscendantAt(double julianDayUt, KundaliCalculationRequest request) =>
        KundaliEngine.Normalize(AscendantCalculator.TropicalLongitude(julianDayUt, (double)request.Latitude,
            (double)request.Longitude) - ayanamsa.GetDegrees(julianDayUt));

    private sealed record DayFrame(DayOfWeek Weekday, bool IsDay, double Sunrise, double Sunset, double NextSunrise);

    /// <summary>The Vedic day containing the birth, or null where the Sun does not rise or set.</summary>
    private DayFrame? Frame(Instant birth, KundaliCalculationRequest request)
    {
        var zone = DateTimeZoneProviders.Tzdb[request.TimezoneId];
        var location = new GeoCoordinate((double)request.Latitude, (double)request.Longitude);
        var definition = ShadbalaMomentCalculator.Sunrise;
        try
        {
            var date = birth.InZone(zone).Date;
            if (birth < sunEvents.CalculateSunrise(date, location, zone, definition))
                date = date.PlusDays(-1);

            var sunrise = sunEvents.CalculateSunrise(date, location, zone, definition);
            var sunset = sunEvents.CalculateSunset(date, location, zone, definition);
            var nextSunrise = sunEvents.CalculateSunrise(date.PlusDays(1), location, zone, definition);
            if (sunset <= sunrise || nextSunrise <= sunset || birth < sunrise || birth >= nextSunrise)
                return null;

            return new DayFrame((DayOfWeek)((int)date.DayOfWeek % 7), birth < sunset, JulianDay.FromInstant(sunrise),
                JulianDay.FromInstant(sunset), JulianDay.FromInstant(nextSunrise));
        }
        catch (SunEventNotFoundException)
        {
            return null;
        }
    }
}
