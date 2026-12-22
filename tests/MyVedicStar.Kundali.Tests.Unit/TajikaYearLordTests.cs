using Microsoft.Extensions.DependencyInjection;
using MyVedicStar.Astronomy.Calculation;
using MyVedicStar.Astronomy.Core;
using MyVedicStar.Kundali.Calculation;
using MyVedicStar.VedicProfiles.Shared;

namespace MyVedicStar.Kundali.Tests.Unit;

/// <summary>
/// Tajika aspects, Pancha-vargiya bala and the lord of the year, against the worked examples printed in K. S. Charak,
/// <i>A Textbook of Varshaphala</i> (3rd ed.): the "Example Chart" (annual chart of 20 August 1984, 13:17:29 IST,
/// Bombay; chapters III, VI and VII) and Chart VII-1 (annual chart of 16 November 1989).
/// </summary>
public sealed class TajikaYearLordTests
{
    /// <summary>Sign (0 = Aries), degrees and minutes to a sidereal longitude.</summary>
    private static double At(int sign, int degrees, int minutes) => (sign * 30.0) + degrees + (minutes / 60.0);

    /// <summary>Charak ch. III (g): the planets of the Example Chart, Lahiri, for the Varshapravesha.</summary>
    private static readonly Dictionary<string, double> ExampleChart = new(StringComparer.Ordinal)
    {
        ["Sun"] = At(4, 3, 50),       // Leo 3°50'
        ["Moon"] = At(1, 9, 40),      // Taurus 9°40'
        ["Mars"] = At(7, 7, 42),      // Scorpio 7°42'
        ["Mercury"] = At(4, 18, 20),  // Leo 18°20' (R)
        ["Jupiter"] = At(8, 9, 38),   // Sagittarius 9°38' (R)
        ["Venus"] = At(4, 21, 45),    // Leo 21°45'
        ["Saturn"] = At(6, 17, 13)    // Libra 17°13'
    };

    /// <summary>The Example Chart's ascendant, Scorpio 9°26' (Charak ch. III (f)).</summary>
    private static readonly double ExampleAscendant = At(7, 9, 26);

    [Fact]
    public void Pancha_vargiya_bala_reproduces_charaks_table_VI_10_to_the_printed_third_decimal()
    {
        var strengths = PanchaVargiyaBala.Compute(ExampleChart);

        // Charak's decimal Vishwa bala (ch. VI). He truncates sub-units, so his figures sit at most 0.005 below ours.
        var printed = new Dictionary<string, double>
        {
            ["Sun"] = 14.337, ["Moon"] = 8.875, ["Mars"] = 14.016, ["Mercury"] = 13.008, ["Jupiter"] = 14.766,
            ["Venus"] = 5.666, ["Saturn"] = 16.796
        };
        foreach (var (graha, value) in printed)
            Assert.InRange(strengths[graha].VishwaBala - value, -0.001, 0.005);

        // And component by component for the Sun (tables VI-5, VI-7, VI-9): own sign 30; Uchcha 7:21; Hadda of Jupiter,
        // a friend, 11:15; Drekkana of Saturn, a friend, 7:30; Navamsa of Venus, an enemy, 1:15.
        var sun = strengths["Sun"];
        Assert.Equal(30.0, sun.Kshetra);
        Assert.Equal(7 + (21 / 60.0), sun.Uchcha, 0.02);
        Assert.Equal(11.25, sun.Hadda);
        Assert.Equal(7.5, sun.Drekkana);
        Assert.Equal(1.25, sun.Navamsa);
    }

    [Fact]
    public void Each_varga_lord_matches_the_lords_charak_tabulates_for_the_example_chart()
    {
        // Table VI-5 (Hadda) and table VI-7 (Tajika Drekkana).
        string[] hadda = ["Jupiter", "Mercury", "Venus", "Mercury", "Jupiter", "Mercury", "Jupiter"];
        string[] drekkana = ["Saturn", "Mercury", "Mars", "Jupiter", "Mercury", "Mars", "Saturn"];

        for (var index = 0; index < Tajika.Grahas.Count; index++)
        {
            var longitude = ExampleChart[Tajika.Grahas[index]];
            Assert.Equal(hadda[index], Tajika.HaddaLordAt(longitude));
            Assert.Equal(drekkana[index], Tajika.DrekkanaLordAt(longitude));
        }
    }

    [Fact]
    public void The_sun_is_lord_of_the_example_year_because_jupiter_though_stronger_does_not_aspect_the_lagna()
    {
        // Charak ch. VII: Muntha in Sagittarius (Leo natal lagna + 40 years) -> Jupiter; Janma lagna Leo -> Sun; Varsha
        // lagna Scorpio -> Mars; Tri-rashi (Scorpio, day) -> Mars; Dina-ratri (day, Sun in Leo) -> Sun. Jupiter is the
        // strongest but in the 2nd from the lagna; of Mars (1st) and the Sun (10th) the Sun is stronger.
        var result = Varsheshwara.Select(natalAscendantSign: 4, munthaSign: 8, ExampleAscendant, ExampleChart);

        Assert.True(result.DayReturn);
        Assert.Equal(
        [
            ("muntha-pati", "Jupiter"), ("janma-lagna-pati", "Sun"), ("varsha-lagna-pati", "Mars"),
            ("tri-rashi-pati", "Mars"), ("dina-ratri-pati", "Sun")
        ], result.OfficeBearers.Select(office => (office.Office, office.Graha)));
        Assert.Equal("Sun", result.YearLord);
        Assert.Equal(Varsheshwara.Rules.StrongestAspecting, result.Rule);
    }

    /// <summary>Charak Chart VII-1 (16 Nov 1989): Gemini 12°53' rising for a Cancer native, Muntha lord Venus.</summary>
    private static readonly Dictionary<string, double> MoonChart = new(StringComparer.Ordinal)
    {
        ["Sun"] = At(7, 0, 40),       // Scorpio 0°40'
        ["Moon"] = At(2, 18, 51),     // Gemini 18°51'
        ["Mars"] = At(6, 14, 43),     // Libra 14°43'
        ["Mercury"] = At(7, 4, 8),    // Scorpio 4°08'
        ["Jupiter"] = At(2, 16, 35),  // Gemini 16°35' (R)
        ["Venus"] = At(8, 17, 28),    // Sagittarius 17°28'
        ["Saturn"] = At(8, 16, 51)    // Sagittarius 16°51'
    };

    [Fact]
    public void The_moon_is_passed_over_and_venus_takes_the_year_in_charaks_chart_VII_1()
    {
        // Office-bearers: Moon (Janma lagna Cancer), Mercury (Varsha lagna, Tri-rashi at night, Dina-ratri: Moon in
        // Gemini), Venus (Muntha). The Moon is strongest (Charak: 12.471) but not in either special circumstance;
        // Mercury (10.821) is in the 6th and does not aspect; Venus in the 7th does, and takes the year.
        var result = Varsheshwara.Select(natalAscendantSign: 3, munthaSign: 1, At(2, 12, 53), MoonChart);

        Assert.False(result.DayReturn);
        Assert.Equal("Venus", result.YearLord);
        Assert.Equal(Varsheshwara.Rules.MoonPassedOver, result.Rule);
        Assert.InRange(result.Strengths["Moon"].VishwaBala - 12.471, -0.001, 0.007);
        Assert.InRange(result.Strengths["Mercury"].VishwaBala - 10.821, -0.001, 0.005);
        Assert.True(result.Strengths["Moon"].VishwaBala > result.Strengths["Mercury"].VishwaBala);
        Assert.True(result.Strengths["Mercury"].VishwaBala > result.Strengths["Venus"].VishwaBala);
    }

    [Fact]
    public void With_no_office_bearer_aspecting_the_lagna_the_muntha_lord_takes_the_year()
    {
        // Every graha in the 2nd from an Aries lagna (Taurus) except the Sun in the 12th: no Tajika aspect on the lagna.
        var chart = Tajika.Grahas.ToDictionary(graha => graha, _ => At(1, 15, 0), StringComparer.Ordinal);
        chart["Sun"] = At(11, 20, 0);

        var result = Varsheshwara.Select(natalAscendantSign: 5, munthaSign: 9, At(0, 10, 0), chart);

        Assert.Equal("Saturn", result.YearLord);
        Assert.Equal(Varsheshwara.Rules.MunthaLordNoAspect, result.Rule);
    }

    [Fact]
    public void The_moon_alone_aspecting_hands_the_year_to_the_graha_in_ithasala_with_it()
    {
        // Lagna Leo 20°, night (the Sun in the 2nd). Office-bearers: Moon (Muntha Cancer, Janma lagna Cancer), Sun (Varsha
        // lagna Leo, Tri-rashi Leo by night), Jupiter (Dina-ratri: Moon in Sagittarius). The Sun (2nd) and Jupiter (8th)
        // do not aspect; only the Moon, in the 5th, does. Passed over, the year goes to the graha in Ithasala with it:
        // Mars, also in Sagittarius at 14° to the Moon's 10° - the faster Moon behind, within (12 + 8) / 2 = 10°.
        var chart = new Dictionary<string, double>(StringComparer.Ordinal)
        {
            ["Sun"] = At(5, 2, 0), ["Moon"] = At(8, 10, 0), ["Mars"] = At(8, 14, 0), ["Mercury"] = At(5, 20, 0),
            ["Jupiter"] = At(11, 5, 0), ["Venus"] = At(6, 2, 0), ["Saturn"] = At(11, 25, 0)
        };

        var result = Varsheshwara.Select(natalAscendantSign: 3, munthaSign: 3, At(4, 20, 0), chart);

        Assert.False(result.DayReturn);
        Assert.Equal("Moon", result.OfficeBearers[0].Graha);
        Assert.Equal("Mars", result.YearLord);
        Assert.Equal(Varsheshwara.Rules.MoonIthasala, result.Rule);
    }

    [Fact]
    public void Tajika_aspects_relations_and_tables_follow_charak()
    {
        // Aspected houses 1, 3, 4, 5, 7, 9, 10, 11; none on 2, 6, 8, 12.
        Assert.Equal([1, 3, 4, 5, 7, 9, 10, 11],
            Enumerable.Range(0, 12).Where(sign => Tajika.Aspects(0, sign)).Select(sign => sign + 1));
        Assert.Equal(Tajika.Relations.Friend, Tajika.RelationBetween(4, 8));   // 5th
        Assert.Equal(Tajika.Relations.Enemy, Tajika.RelationBetween(4, 1));    // 10th
        Assert.Equal(Tajika.Relations.Neutral, Tajika.RelationBetween(1, 8));  // 8th

        // Every Hadda row spans the whole sign, and the Sun and Moon own none.
        Assert.All(Tajika.HaddaRows, row =>
        {
            Assert.Equal(30, row.Sum(entry => entry.Degrees));
            Assert.DoesNotContain(row, entry => entry.Lord is "Sun" or "Moon");
        });

        // Table VII-1, both columns.
        Assert.Equal("Sun", Tajika.TriRashiPati(0, dayReturn: true));
        Assert.Equal("Jupiter", Tajika.TriRashiPati(0, dayReturn: false));
        Assert.Equal("Mercury", Tajika.TriRashiPati(2, dayReturn: false));
        Assert.Equal("Moon", Tajika.TriRashiPati(11, dayReturn: true));

        // Day exactly when the Sun is above the ecliptic horizon (houses 7-12 by degree).
        Assert.True(Tajika.IsDayReturn(sunLongitude: 280, ascendantLongitude: 10));
        Assert.False(Tajika.IsDayReturn(sunLongitude: 100, ascendantLongitude: 10));
        Assert.True(Tajika.IsDayReturn(sunLongitude: 10, ascendantLongitude: 10));
        Assert.False(Tajika.IsDayReturn(sunLongitude: 190, ascendantLongitude: 10));
    }

    [Fact]
    public void The_engine_publishes_the_sun_as_lord_of_the_example_year_from_the_birth_data_alone()
    {
        // The native of Charak's Example Chart: 20 August 1944, 07:11 IST, Bombay (Charak ch. III). India kept war time
        // (UTC+6:30) in 1944, which the tz database records, so 07:11 IST is 08:11 on the Asia/Kolkata wall clock.
        using var services = new ServiceCollection().AddAstronomy().BuildServiceProvider();
        var engine = new KundaliEngine(services.GetRequiredService<IEphemeris>(),
            services.GetRequiredService<IAyanamsa>())
        {
            GrahaProvider = services.GetRequiredService<IGrahaPositionsProvider>(),
            PlanetaryReferences = PlanetaryReferences.LoadFromAncestors(AppContext.BaseDirectory),
            AscendantReferences = AscendantTests.CheckedInReferences()
        };
        var request = new KundaliCalculationRequest(new DateOnly(1944, 8, 20), BirthTimeMode.Known,
            new TimeOnly(8, 11), 18.9750m, 72.8258m, "Asia/Kolkata", "Lahiri");

        var chart = engine.CalculateAnnualChart(request, 1984);

        // The return the engine finds is Charak's Varshapravesha (13:17:29 IST = 07:47:29 UT) to within minutes, and
        // the annual lagna is his Scorpio.
        Assert.InRange((chart.ReturnInstantUtc!.Value - new DateTimeOffset(1984, 8, 20, 7, 47, 29, TimeSpan.Zero))
            .TotalMinutes, -20, 20);
        Assert.Equal(7, KundaliEngine.SignOf(chart.AnnualAscendantSiderealLongitude!.Value));
        Assert.Equal(8, chart.MunthaSign);
        Assert.Equal("Sun", chart.YearLord!.Graha);
        Assert.Equal(Varsheshwara.Rules.StrongestAspecting, chart.YearLord.Rule);
        Assert.True(chart.YearLord.DayReturn);
        Assert.DoesNotContain(chart.Gaps, gap => gap.Path == KundaliAnnualChartPaths.YearLord);
    }
}
