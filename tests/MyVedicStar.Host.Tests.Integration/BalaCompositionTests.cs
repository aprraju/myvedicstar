using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.DependencyInjection;
using MyVedicStar.Kundali.Business;
using MyVedicStar.Kundali.Calculation;
using MyVedicStar.VedicProfiles.Shared;
using Xunit;

namespace MyVedicStar.Host.Tests.Integration;

/// <summary>
/// The Bala rules as the deployed host composes them: the Integration adapter is resolved from the container with the
/// host's own astronomy services (sunrise, sidereal time, ayanamsa), and produces a complete six-component Shadbala and
/// a twelve-house Bhava Bala for a real chart.
/// </summary>
/// <remarks>Without this, a missing astronomy registration would leave every unit test green (they compose the rules
/// themselves) while production failed to resolve the adapter or silently lost Kala and Chesta.</remarks>
public sealed class BalaCompositionTests
{
    [Fact]
    public void The_composed_rules_compute_all_six_components_and_twelve_houses_for_a_real_chart()
    {
        using var factory = new SharedHostTests.CombinedFactory();
        using var analytical = factory.WithWebHostBuilder(builder =>
            builder.UseSetting("Astronomy:Provider", "analytical"));
        using var scope = analytical.Services.CreateScope();
        var services = scope.ServiceProvider;

        var request = new KundaliCalculationRequest(new DateOnly(1990, 5, 14), BirthTimeMode.Known,
            new TimeOnly(6, 45), 12.9716m, 77.5946m, "Asia/Kolkata", "Lahiri");
        var chart = services.GetRequiredService<IKundaliEngine>().Calculate(request);
        var longitudes = chart.GrahaPositions!.Published
            .ToDictionary(graha => graha.Graha, graha => graha.SiderealLongitude!.Value, StringComparer.Ordinal);

        var rules = services.GetRequiredService<IKundaliShadbalaRules>();
        var bala = rules.Compute(new KundaliBalaInput(
            new KundaliEngineInput(request.BirthDate, request.BirthTimeMode, request.BirthTime, request.Latitude,
                request.Longitude, request.TimezoneId, request.Ayanamsa),
            longitudes, chart.SiderealAscendantLongitude, null));

        Assert.Equal(Shadbala.RulesVersion, rules.RulesVersion);
        Assert.True(bala.Complete, string.Join(", ", bala.Gaps.Select(gap => $"{gap.Path}: {gap.Reason}")));
        Assert.Empty(bala.Gaps);
        Assert.All(bala.Planets, planet => Assert.Equal(Shadbala.AllComponents, planet.ComponentsInTotal));
        Assert.Equal(Enumerable.Range(1, 12), bala.Houses.Select(house => house.House));
    }
}
