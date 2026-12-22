using Microsoft.Extensions.DependencyInjection;
using MyVedicStar.Astronomy.Calculation;
using MyVedicStar.Kundali.Calculation;
using MyVedicStar.VedicProfiles.Shared;
using Xunit;

namespace MyVedicStar.Kundali.Tests.Unit;

/// <summary>
/// Jaimini karakas, Karakamsa and Arudha padas (BPHS 29.2-4) and the upagrahas (BPHS 3.61-73) on hand-worked synthetic
/// charts, so each rule is visible in the expected values.
/// </summary>
public sealed class JaiminiUpagrahaTests
{
    // Lagna Aries. Aries: Sun 10.5, Mars 29, Mercury 20, Venus 5. Taurus: Moon 15.2, Ketu 0. Cancer: Jupiter 10.1.
    // Scorpio: Rahu 0. Sagittarius: Saturn 10.
    private static readonly Dictionary<string, double> Chart = new(StringComparer.Ordinal)
    {
        ["Sun"] = 10.5, ["Moon"] = 45.2, ["Mars"] = 29.0, ["Mercury"] = 20.0, ["Jupiter"] = 100.1, ["Venus"] = 5.0,
        ["Saturn"] = 250.0, ["Rahu"] = 210.0, ["Ketu"] = 30.0,
    };

    [Theory]
    [InlineData(JaiminiKarakas.SevenKarakaScheme)]
    [InlineData(JaiminiKarakas.EightKarakaScheme)]
    public void The_atmakaraka_is_the_karakas_sections_for_the_same_scheme(string scheme)
    {
        Assert.Equal(JaiminiKarakas.Chara(Chart, scheme)![0], Jaimini.Compute(Chart, 5.0, scheme).Atmakaraka);
    }

    [Theory]
    // Seven karakas: Mars at 29° Aries is the Atmakaraka; the ninth navamsa of Aries is Sagittarius.
    [InlineData(JaiminiKarakas.SevenKarakaScheme, "Mars", 8)]
    // Eight karakas: Rahu at 0° Scorpio counts 30 - 0 = 30° and outranks Mars; the first navamsa of Scorpio (a water
    // sign) is Cancer.
    [InlineData(JaiminiKarakas.EightKarakaScheme, "Rahu", 3)]
    public void Karakamsa_is_the_navamsa_sign_of_the_atmakaraka(string scheme, string atmakaraka, int karakamsa)
    {
        var points = Jaimini.Compute(Chart, 5.0, scheme);
        Assert.Equal(atmakaraka, points.Atmakaraka.Graha);
        Assert.Equal(karakamsa, points.KarakamsaSign);
    }

    [Theory]
    [InlineData(1, 9, "Mars", true)] // Mars in Aries itself: pada = Aries, moved to the 10th, Capricorn.
    [InlineData(2, 11, "Venus", false)] // Venus 12th from Taurus; 12th from Venus is Pisces.
    [InlineData(4, 11, "Moon", false)] // Moon 11th from Cancer; 11th from Taurus is Pisces.
    [InlineData(7, 3, "Venus", true)] // Venus 7th from Libra: pada = Libra itself, moved to the 10th, Cancer.
    [InlineData(8, 5, "Mars", false)] // Scorpio: Mars (3 conjoined) beats Ketu (1); 6th from Scorpio is Aries; 6th from Aries is Virgo.
    [InlineData(11, 6, "Saturn", false)] // Aquarius: Saturn and Rahu tie on conjunctions and exaltation; Saturn more advanced.
    public void Arudha_padas_follow_bphs_29(int house, int sign, string lord, bool exception)
    {
        var pada = Jaimini.Compute(Chart, 5.0, JaiminiKarakas.SevenKarakaScheme).Padas[house - 1];
        Assert.Equal((house, sign, lord, exception), (pada.House, pada.Sign, pada.Lord, pada.Exception));
    }

    [Fact]
    public void A_pada_in_the_seventh_moves_to_the_fourth()
    {
        // Aries with Mars in Cancer (4th): the count lands on Libra, the 7th from Aries, so the pada is Cancer.
        var chart = new Dictionary<string, double>(Chart, StringComparer.Ordinal) { ["Mars"] = 95.0 };
        var pada = Jaimini.Pada(1, 0, chart);
        Assert.Equal(3, pada.Sign);
        Assert.True(pada.Exception);
    }

    [Fact]
    public void Sun_based_upagrahas_follow_bphs_3_61_and_close_on_upaketu()
    {
        var points = UpagrahaCalculator.SunBased(10.0).ToDictionary(point => point.Name, point => point.Longitude);
        Assert.Equal(143.3333, points["Dhuma"], 4);
        Assert.Equal(216.6667, points["Vyatipata"], 4);
        Assert.Equal(36.6667, points["Parivesha"], 4);
        Assert.Equal(323.3333, points["Indrachapa"], 4);
        // Upaketu is always the Sun less one sign - the arithmetic closes on itself.
        Assert.Equal(340.0, points["Upaketu"], 6);
    }

    private static readonly ServiceProvider Astronomy = new ServiceCollection().AddAstronomy().BuildServiceProvider();

    private static (UpagrahaSet Set, double Sun) Cast(DateOnly date, TimeOnly time)
    {
        var request = new KundaliCalculationRequest(date, BirthTimeMode.Known, time, 17.385m, 78.4867m,
            "Asia/Kolkata", "Lahiri");
        var ayanamsa = Astronomy.GetRequiredService<IAyanamsa>();
        var ephemeris = Astronomy.GetRequiredService<IEphemeris>();
        var julianDay = JulianDay.FromInstant(KundaliEngine.ResolveBirthInstant(request));
        var sun = KundaliEngine.Normalize(ephemeris.GetSunLongitude(julianDay) - ayanamsa.GetDegrees(julianDay));
        var calculator = new UpagrahaCalculator(ayanamsa, Astronomy.GetRequiredService<ISunEventCalculator>(),
            AscendantCalculator.Validate(AscendantTests.CheckedInReferences()));
        return (calculator.Compute(request, sun), sun);
    }

    private static double Separation(double a, double b) => KundaliEngine.Normalize(a - b + 180.0) - 180.0;

    [Fact]
    public void On_a_saturday_day_gulika_rises_at_sunrise_and_mandi_two_ghatis_later()
    {
        // Saturday 2026-12-19, mid-morning, Hyderabad. Saturn rules the first eighth of a Saturday: Gulika is the
        // ascendant at sunrise, which is the Sun itself (disc-centre sunrise). Mandi is 2 of 30 ghatis into the day,
        // about 44 minutes later, roughly half a sign further on.
        var (set, sun) = Cast(new DateOnly(2026, 12, 19), new TimeOnly(10, 0));
        var points = set.TimeBased.ToDictionary(point => point.Name, point => point.Longitude);

        Assert.Null(set.TimeBasedWithheldReason);
        Assert.InRange(Math.Abs(Separation(points["Gulika"], sun)), 0.0, 0.5);
        Assert.InRange(Separation(points["Mandi"], sun), 8.0, 18.0);
    }

    [Fact]
    public void Before_sunrise_the_previous_vedic_day_and_its_night_rule()
    {
        // 04:00 on Sunday 2026-12-20 is still Saturday's night. The night's first part is ruled by the fifth lord from
        // Saturn (Mercury), so Saturn's part is the fifth (index 4) - well before 04:00 in a ~13-hour night.
        var (set, _) = Cast(new DateOnly(2026, 12, 20), new TimeOnly(4, 0));
        Assert.Null(set.TimeBasedWithheldReason);
        Assert.Equal(["Gulika", "Mandi"], set.TimeBased.Select(point => point.Name));
    }

    [Fact]
    public void An_inexact_birth_time_withholds_gulika_and_mandi_but_not_the_sun_based_points()
    {
        var calculator = new UpagrahaCalculator(Astronomy.GetRequiredService<IAyanamsa>(),
            Astronomy.GetRequiredService<ISunEventCalculator>(),
            AscendantCalculator.Validate(AscendantTests.CheckedInReferences()));
        var set = calculator.Compute(new KundaliCalculationRequest(new DateOnly(2001, 1, 1), BirthTimeMode.Unknown,
            null, 17.385m, 78.4867m, "Asia/Kolkata", "Lahiri"), 260.0);
        Assert.Equal(5, set.SunBased.Count);
        Assert.Empty(set.TimeBased);
        Assert.Equal(KundaliCalculationReasons.RequiresExactBirthTime, set.TimeBasedWithheldReason);
    }
}
