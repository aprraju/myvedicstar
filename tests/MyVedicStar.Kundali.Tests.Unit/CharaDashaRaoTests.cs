using Microsoft.Extensions.DependencyInjection;
using MyVedicStar.Astronomy.Calculation;
using MyVedicStar.Astronomy.Core;
using MyVedicStar.Kundali.Calculation;
using MyVedicStar.VedicProfiles.Shared;
using NodaTime;

namespace MyVedicStar.Kundali.Tests.Unit;

/// <summary>
/// K. N. Rao's Chara dasha against two published timelines: the worked table in T. K. Bhowmik's "Chara Dasha Lesson 1"
/// (built on Rao's <i>Predicting through Jaimini's Chara Dasha</i>; chart of 22 Mar 2013, 12:00, New Delhi) and Rao's own
/// dates for Indira Gandhi (Journal of Astrology, "Jaimini Chara Dasha - Indira Gandhi": Aries 1935-1939, Pisces
/// 1939-1949 with its antardashas, Virgo running in June 1980, Leo 1983-1992).
/// </summary>
public sealed class CharaDashaRaoTests
{
    private static KundaliEngine Engine()
    {
        var services = new ServiceCollection().AddAstronomy().BuildServiceProvider();
        return new KundaliEngine(services.GetRequiredService<IEphemeris>(), services.GetRequiredService<IAyanamsa>())
        {
            GrahaProvider = services.GetRequiredService<IGrahaPositionsProvider>(),
            PlanetaryReferences = PlanetaryReferences.LoadFromAncestors(AppContext.BaseDirectory),
            AscendantReferences = AscendantTests.CheckedInReferences()
        };
    }

    [Fact]
    public void The_engine_reproduces_the_lessons_worked_table_sign_by_sign()
    {
        // Gemini lagna, so the 9th is Aquarius (even-footed) and the sequence runs backward from Gemini. The table:
        // Gemini 8, Taurus 10, Aries 11, Pisces 10, Aquarius 4, Capricorn 3, Sagittarius 5, Scorpio 4, Libra 5, Virgo 7,
        // Leo 5, Cancer 12 (2013-2097). Capricorn stays 3 with Saturn exalted in Libra and Libra 5 with Venus exalted in
        // Pisces: Rao makes no exaltation adjustment. Aquarius counts to Saturn and Rahu together in Libra; Scorpio
        // counts to Mars (with the Sun and Venus) rather than to Ketu (alone).
        var result = Engine().Calculate(new KundaliCalculationRequest(new DateOnly(2013, 3, 22), BirthTimeMode.Known,
            new TimeOnly(12, 0), 28.6139m, 77.2090m, "Asia/Kolkata", "Lahiri"));

        var periods = result.CharaSignPeriods!;
        Assert.Equal(
        [
            ("Gemini", 8), ("Taurus", 10), ("Aries", 11), ("Pisces", 10), ("Aquarius", 4), ("Capricorn", 3),
            ("Sagittarius", 5), ("Scorpio", 4), ("Libra", 5), ("Virgo", 7), ("Leo", 5), ("Cancer", 12)
        ], periods.Take(12).Select(period => (period.Sign, period.Years)));
        Assert.Equal(2013, periods[0].StartUtc.Year);
        Assert.Equal(2097, periods[11].EndUtc.Year);
        Assert.DoesNotContain(result.Gaps, gap => gap.Path == nameof(KundaliCalculationResult.CharaSignPeriods));

        // The second cycle is 12 minus the first; Cancer's 12 leaves 0, so it does not reappear.
        Assert.Equal(("Gemini", 4), (periods[12].Sign, periods[12].Years));
        Assert.Equal(11, periods.Count - 12);
        Assert.All(periods.Zip(periods.Skip(1)), pair => Assert.Equal(pair.First.EndUtc, pair.Second.StartUtc));
    }

    [Fact]
    public void The_engine_reproduces_raos_published_dates_for_indira_gandhi()
    {
        // 19 Nov 1917, 23:11 IST, Allahabad: Cancer lagna, 9th Pisces, so the sequence runs backward from Cancer.
        var result = Engine().Calculate(new KundaliCalculationRequest(new DateOnly(1917, 11, 19), BirthTimeMode.Known,
            new TimeOnly(23, 11), 25.4358m, 81.8463m, "Asia/Kolkata", "Lahiri"));

        var periods = result.CharaSignPeriods!.Take(12).ToArray();
        Assert.Equal(["Cancer", "Gemini", "Taurus", "Aries", "Pisces", "Aquarius", "Capricorn", "Sagittarius",
            "Scorpio", "Libra", "Virgo", "Leo"], periods.Select(period => period.Sign));

        var aries = periods.Single(period => period.Sign == "Aries");
        Assert.Equal((1935, 1939), (aries.StartUtc.Year, aries.EndUtc.Year));
        var pisces = periods.Single(period => period.Sign == "Pisces");
        Assert.Equal((1939, 1949), (pisces.StartUtc.Year, pisces.EndUtc.Year));
        var virgo = periods.Single(period => period.Sign == "Virgo");
        Assert.True(virgo.StartUtc.Year <= 1980 && virgo.EndUtc.Year >= 1980);
        // Leo 1983-1992 needs Scorpio = 9 years: Mars (Leo 17°) and Ketu (Gemini 10°) are both alone and neither is
        // exalted, so the one further advanced in its sign - Mars - is counted to.
        Assert.Equal(9, periods.Single(period => period.Sign == "Scorpio").Years);
        var leo = periods.Single(period => period.Sign == "Leo");
        Assert.Equal((1983, 1992), (leo.StartUtc.Year, leo.EndUtc.Year));

        // Pisces antardashas run forward from Aries (9th from Pisces is Scorpio, odd-footed), ten months each:
        // Aries from Nov 1939, ... Libra to Sep 1945, Scorpio to Jul 1946, Pisces last.
        var antardashas = CharaDasha.BuildAntardashas(new CharaPeriod(pisces.Sign,
            Instant.FromDateTimeOffset(pisces.StartUtc), Instant.FromDateTimeOffset(pisces.EndUtc), pisces.Years));
        Assert.Equal(["Aries", "Taurus", "Gemini", "Cancer", "Leo", "Virgo", "Libra", "Scorpio", "Sagittarius",
            "Capricorn", "Aquarius", "Pisces"], antardashas.Select(period => period.Sign));
        Assert.Equal((1939, 11), (antardashas[0].StartUtc.ToDateTimeUtc().Year, antardashas[0].StartUtc.ToDateTimeUtc().Month));
        Assert.Equal((1945, 9), (antardashas[6].EndUtc.ToDateTimeUtc().Year, antardashas[6].EndUtc.ToDateTimeUtc().Month));
        Assert.Equal((1946, 7), (antardashas[7].EndUtc.ToDateTimeUtc().Year, antardashas[7].EndUtc.ToDateTimeUtc().Month));
    }

    [Fact]
    public void Dual_lordship_follows_raos_order_of_strength()
    {
        // Longitudes for the nine grahas; only Scorpio's lords matter here. Everything else is parked in Gemini.
        Dictionary<string, double> Chart(double mars, double ketu, double sun = 75) => new(StringComparer.Ordinal)
        {
            ["Sun"] = sun, ["Moon"] = 75, ["Mercury"] = 75, ["Jupiter"] = 75, ["Venus"] = 75, ["Saturn"] = 75,
            ["Rahu"] = 75, ["Mars"] = mars, ["Ketu"] = ketu
        };

        // Both in Scorpio: 12. One in Scorpio: count to the other (Ketu in Pisces: Scorpio..Pisces = 5, so 4).
        Assert.Equal(12, CharaDasha.RaoYears(7, Chart(mars: 215, ketu: 225)));
        Assert.Equal(4, CharaDasha.RaoYears(7, Chart(mars: 215, ketu: 345)));
        // Both outside, Mars conjoined with the Sun in Leo: Mars (Scorpio..Leo = 10, so 9).
        Assert.Equal(9, CharaDasha.RaoYears(7, Chart(mars: 125, ketu: 345, sun: 128)));
        // Both alone: exalted Ketu (Sagittarius) beats Mars in Leo (Scorpio..Sagittarius = 2, so 1).
        Assert.Equal(1, CharaDasha.RaoYears(7, Chart(mars: 125, ketu: 245)));
        // Both alone, neither exalted: the one further advanced in its sign (Ketu, Pisces 20° against Leo 5°).
        Assert.Equal(4, CharaDasha.RaoYears(7, Chart(mars: 125, ketu: 350)));
    }

    [Fact]
    public void Without_a_published_ascendant_chara_is_withheld_with_the_ascendant_reason()
    {
        var services = new ServiceCollection().AddAstronomy().BuildServiceProvider();
        var engine = new KundaliEngine(services.GetRequiredService<IEphemeris>(), services.GetRequiredService<IAyanamsa>())
        {
            GrahaProvider = services.GetRequiredService<IGrahaPositionsProvider>(),
            PlanetaryReferences = PlanetaryReferences.LoadFromAncestors(AppContext.BaseDirectory)
        };

        var result = engine.Calculate(new KundaliCalculationRequest(new DateOnly(2013, 3, 22), BirthTimeMode.Known,
            new TimeOnly(12, 0), 28.6139m, 77.2090m, "Asia/Kolkata", "Lahiri"));

        Assert.Null(result.CharaSignPeriods);
        Assert.Equal(KundaliCalculationReasons.UnvalidatedReference,
            Assert.Single(result.Gaps, gap => gap.Path == nameof(KundaliCalculationResult.CharaSignPeriods)).Reason);
    }
}
