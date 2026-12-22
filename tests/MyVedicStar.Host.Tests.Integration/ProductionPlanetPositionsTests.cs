using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using MyVedicStar.Astronomy.Calculation;
using MyVedicStar.Astronomy.Core;
using Xunit;

namespace MyVedicStar.Host.Tests.Integration;

/// <summary>
/// The sidereal planets the production composition publishes agree with JPL Horizons.
/// </summary>
/// <remarks>
/// <para>Until astronomy 1.24.0 the analytical provider published Mercury..Saturn in the J2000 frame while the Lahiri
/// ayanamsa, Sun and Moon are of date, so every planet in production was 16-30' too high (1973 birth charts, against
/// AstroSage and Horizons). This composes the provider exactly as the API host does under the production settings.</para>
/// <para>Reference: JPL Horizons observer table, <c>CENTER='500@399'</c>, <c>QUANTITIES='31'</c> (apparent ecliptic of
/// date), <c>TLIST='1973-02-06 17:00'</c> UT, COMMAND 10/301/199/299/499/599/699, fetched 2026-12-22. Horizons is
/// referred to the true equinox; nutation in longitude at this instant is +17.8" (Meeus ch. 22), removed to give the expected mean-of-date
/// values below. Tolerances are the analytical series' documented error (Jupiter/Saturn: 400"/600" Keplerian
/// elements), each well under the 1358" frame defect.</para>
/// </remarks>
public sealed class ProductionPlanetPositionsTests
{
    private const double JulianDayUt = 2441720.2083333333; // 1973-02-06 17:00 UT

    public static TheoryData<Graha, double, double> Rows() => new()
    {
        // graha, Horizons apparent ecliptic-of-date longitude (deg), tolerance (arcmin)
        { Graha.Sun, 317.7854730, 0.5 },
        { Graha.Moon, 358.0386404, 2 },
        { Graha.Mercury, 324.3944582, 3 },
        { Graha.Venus, 302.4130328, 3 },
        { Graha.Mars, 266.1482686, 3 },
        { Graha.Jupiter, 296.3285991, 10 },
        { Graha.Saturn, 73.6774876, 12 },
    };

    [Theory]
    [MemberData(nameof(Rows))]
    public void Production_sidereal_planet_matches_Horizons(Graha graha, double horizonsApparent, double toleranceArcminutes)
    {
        using var provider = ProductionComposition();
        var ayanamsa = provider.GetRequiredService<IAyanamsa>().GetDegrees(JulianDayUt);
        var published = provider.GetRequiredService<IGrahaPositionsProvider>()
            .GetSiderealPositions(JulianDayUt, ayanamsa).Single(position => position.Graha == graha);

        const double nutationDegrees = 17.8 / 3600.0;
        var expected = Normalize(horizonsApparent - nutationDegrees - ayanamsa);
        var residualArcminutes = Signed(published.SiderealLongitude!.Value - expected) * 60.0;

        Assert.True(Math.Abs(residualArcminutes) <= toleranceArcminutes,
            $"{graha}: published {published.SiderealLongitude:F4}, Horizons-derived {expected:F4}, " +
            $"residual {residualArcminutes:F2}' exceeds {toleranceArcminutes}'.");
    }

    private static ServiceProvider ProductionComposition()
    {
        var configuration = new ConfigurationBuilder()
            .SetBasePath(Path.Combine(RepositoryRoot(), "src", "MyVedicStar.API"))
            .AddJsonFile("appsettings.json", optional: false)
            .AddJsonFile("appsettings.Production.json", optional: false)
            .Build();

        var services = new ServiceCollection();
        services.AddAstronomy(
            ProductProviderSelection.Resolve(configuration[AstronomyProviderRegistration.ConfigurationKey]),
            MyVedicStar.Astronomy.Configuration.SpiceProviderComposition.EngineFactory(configuration));
        return services.BuildServiceProvider();
    }

    private static double Normalize(double degrees) => ((degrees % 360.0) + 360.0) % 360.0;

    private static double Signed(double degrees) => ((degrees % 360.0) + 540.0) % 360.0 - 180.0;

    private static string RepositoryRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "MyVedicStar.slnx")))
            directory = directory.Parent;
        return directory?.FullName
            ?? throw new InvalidOperationException("MyVedicStar.slnx was not found above the test output directory.");
    }
}
