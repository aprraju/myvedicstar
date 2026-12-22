using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.DependencyInjection;
using MyVedicStar.Kundali.Business;
using MyVedicStar.VedicProfiles.Shared;
using Xunit;

namespace MyVedicStar.Host.Tests.Integration;

/// <summary>
/// The KP rules through the composed host (engine, adapters and the production analytical provider), so a value lost
/// between the calculation and the port fails here.
/// </summary>
public sealed class KundaliKpCompositionTests
{
    // K. S. Charak's Example Chart (A Textbook of Varshaphala): 20 Aug 1944, 07:11 IST (08:11 war time), Bombay.
    private static KundaliEngineInput Example => new(new DateOnly(1944, 8, 20), BirthTimeMode.Known,
        new TimeOnly(8, 11), 18.9750m, 72.8258m, "Asia/Kolkata", "Lahiri");

    private static double Separation(double a, double b) => Math.Abs(((a - b + 540.0) % 360.0) - 180.0);

    [Fact]
    public void The_kp_chart_is_cast_from_the_published_grahas_with_cusp_one_on_the_ascendant()
    {
        using var factory = new SharedHostTests.CombinedFactory();
        using var analytical = factory.WithWebHostBuilder(builder =>
            builder.UseSetting("Astronomy:Provider", "analytical"));
        using var scope = analytical.Services.CreateScope();
        var engine = scope.ServiceProvider.GetRequiredService<IKundaliCalculationEngine>();
        var kp = scope.ServiceProvider.GetRequiredService<IKundaliKpRules>();

        var natal = engine.Calculate(Example);
        var grahas = natal.GrahaPositions!.Where(graha => graha.SiderealLongitude.HasValue).ToArray();
        Assert.Equal(9, grahas.Length);
        Assert.NotNull(natal.SiderealAscendantLongitude);

        var section = kp.Cast(Example, grahas);

        Assert.Empty(section.Unsupported);
        Assert.Equal(12, section.Cusps.Count);
        Assert.Equal(9, section.Planets.Count);
        Assert.InRange(section.AyanamsaDegrees!.Value, 22.95, 23.02); // about 22°59' in 1944 (23°03'42" in 1950)

        // KP sits about 6' below Lahiri; every planet and cusp 1 move by the same shift.
        var sun = section.Planets.Single(planet => planet.Planet == "Sun");
        var lahiriSun = grahas.Single(graha => graha.Graha == "Sun").SiderealLongitude!.Value;
        var shift = sun.Longitude - lahiriSun;
        Assert.InRange(shift, 0.05, 0.15);
        Assert.True(Separation(section.Cusps[0].Longitude, natal.SiderealAscendantLongitude!.Value + shift) < 1e-4);
        Assert.Equal(12, section.HouseSignificators.Count);
        Assert.All(section.Planets, planet => Assert.InRange(planet.House, 1, 12));
    }

    [Fact]
    public void Ruling_planets_name_the_lords_of_the_moon_and_the_rising_degree()
    {
        using var factory = new SharedHostTests.CombinedFactory();
        using var analytical = factory.WithWebHostBuilder(builder =>
            builder.UseSetting("Astronomy:Provider", "analytical"));
        using var scope = analytical.Services.CreateScope();
        var kp = scope.ServiceProvider.GetRequiredService<IKundaliKpRules>();

        // A Tuesday morning in New Delhi, well after sunrise: the day lord is Mars.
        var ruling = kp.RulingPlanets(new DateTimeOffset(2026, 12, 22, 10, 0, 0, TimeSpan.FromHours(5.5)), 28.6139m,
            77.2090m, "Asia/Kolkata");

        Assert.Equal("Mars", ruling.DayLord);
        Assert.NotNull(ruling.Ascendant);
        Assert.Empty(ruling.Unsupported);
        Assert.Contains(ruling.Moon.StarLord, ruling.RulingPlanets);
        Assert.Equal(ruling.RulingPlanets.Distinct().Count(), ruling.RulingPlanets.Count);
    }
}
