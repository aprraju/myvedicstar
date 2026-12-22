using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.DependencyInjection;
using MyVedicStar.Kundali.Business;
using MyVedicStar.VedicProfiles.Shared;
using Xunit;

namespace MyVedicStar.Host.Tests.Integration;

/// <summary>
/// Chara dasha, Yogini and the lord of the year through the composed calculation port (engine plus adapters, as the
/// host builds them under the production analytical provider), so a value dropped between the engine and the port fails
/// here rather than reaching production as "engine-unavailable".
/// </summary>
public sealed class KundaliTajikaCharaCompositionTests
{
    private static KundaliEngineInput Indira => new(new DateOnly(1917, 11, 19), BirthTimeMode.Known,
        new TimeOnly(23, 11), 25.4358m, 81.8463m, "Asia/Kolkata", "Lahiri");

    [Fact]
    public void The_dasha_timeline_carries_chara_with_its_current_antardasha_and_the_yogini_periods()
    {
        using var factory = new SharedHostTests.CombinedFactory();
        using var analytical = factory.WithWebHostBuilder(builder =>
            builder.UseSetting("Astronomy:Provider", "analytical"));
        using var scope = analytical.Services.CreateScope();
        var engine = scope.ServiceProvider.GetRequiredService<IKundaliCalculationEngine>();

        // K. N. Rao's dates for Indira Gandhi: Pisces mahadasha 1939-1949, its first antardasha Aries (Nov 1939 - Sep 1940).
        var timeline = engine.CalculateDashaTimeline(new KundaliDashaQuery(Indira,
            new DateTimeOffset(1940, 6, 1, 0, 0, 0, TimeSpan.Zero)));

        Assert.NotNull(timeline.CharaSignPeriods);
        Assert.Equal("Cancer", timeline.CharaSignPeriods![0].Sign);
        Assert.Equal(["Pisces", "Aries"], timeline.CharaPeriodPath!.Select(level => level.Lord));
        Assert.Equal(["Mahadasha", "Antara"], timeline.CharaPeriodPath!.Select(level => level.Level));
        Assert.DoesNotContain(timeline.Gaps, gap => gap.Path == "CharaSignPeriods");

        // Regression: the Yogini periods were once dropped by the adapter, so the section always said engine-unavailable.
        Assert.NotNull(timeline.YoginiPeriods);
        Assert.NotEmpty(timeline.YoginiPeriods!);
    }

    [Fact]
    public void The_annual_chart_carries_the_lord_of_the_year()
    {
        using var factory = new SharedHostTests.CombinedFactory();
        using var analytical = factory.WithWebHostBuilder(builder =>
            builder.UseSetting("Astronomy:Provider", "analytical"));
        using var scope = analytical.Services.CreateScope();
        var engine = scope.ServiceProvider.GetRequiredService<IKundaliCalculationEngine>();

        // K. S. Charak's Example Chart (A Textbook of Varshaphala): born 20 Aug 1944, 07:11 IST (08:11 war time),
        // Bombay; for the 1984 return Charak names the Sun lord of the year.
        var chart = engine.CalculateAnnualChart(new KundaliAnnualChartQuery(new KundaliEngineInput(
            new DateOnly(1944, 8, 20), BirthTimeMode.Known, new TimeOnly(8, 11), 18.9750m, 72.8258m, "Asia/Kolkata",
            "Lahiri"), 1984, null));

        Assert.Equal("Sun", chart.YearLord!.Graha);
        Assert.Equal("strongest-aspecting", chart.YearLord.Rule);
        Assert.InRange(chart.YearLord.VishwaBala, 13.5, 15.0);
        Assert.DoesNotContain(chart.Gaps, gap => gap.Path == "varshaphal/annual/year-lord");
    }
}
