using Microsoft.Extensions.Configuration;
using MyVedicStar.Astronomy.Calculation;
using MyVedicStar.Astronomy.Core;
using Xunit;

namespace MyVedicStar.Host.Tests.Integration;

/// <summary>
/// Production selects the analytical provider until the SPICE port is complete.
/// </summary>
/// <remarks>
/// <para>Astronomy 1.23.0 made <c>spice</c> the absent-key default (api#318). The SPICE port answers longitudes through
/// <c>IAstronomyEngine.GetPositions</c>, which still throws <see cref="NotImplementedException"/> (AST-04/AST-05), has no
/// UTC-to-TT seam configured and no mean-node target for Rahu/Ketu. In production every Kundali section therefore
/// returned 500 from 2026-12-16 until this pin.</para>
/// <para>Remove this test together with the pin in <c>appsettings.Production.json</c> once a SPICE-selected host can
/// compute a Kundali end to end.</para>
/// </remarks>
public sealed class ProductionAstronomyProviderTests
{
    [Fact]
    public void Production_settings_pin_the_analytical_provider()
    {
        var configuration = new ConfigurationBuilder()
            .SetBasePath(Path.Combine(RepositoryRoot(), "src", "MyVedicStar.API"))
            .AddJsonFile("appsettings.json", optional: false)
            .AddJsonFile("appsettings.Production.json", optional: false)
            .Build();

        var selection = ProductProviderSelection.Resolve(configuration[AstronomyProviderRegistration.ConfigurationKey]);

        Assert.Equal(ProviderSelection.Analytical, selection);
    }

    private static string RepositoryRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "MyVedicStar.slnx")))
            directory = directory.Parent;
        return directory?.FullName
            ?? throw new InvalidOperationException("MyVedicStar.slnx was not found above the test output directory.");
    }
}
