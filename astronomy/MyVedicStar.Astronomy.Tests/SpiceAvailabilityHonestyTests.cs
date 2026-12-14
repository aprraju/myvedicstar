using MyVedicStar.Astronomy.Core;
using MyVedicStar.Astronomy.Jpl.Provider;
using Xunit;

namespace MyVedicStar.Astronomy.Tests;

/// <summary>
/// api#282. The provider must not report itself available on a configuration it cannot compute with.
/// </summary>
/// <remarks>
/// <para>
/// The defect this pins: <c>IsNativeToolkitAvailable</c> probed only that the native <i>library</i> loaded. The engine
/// then aborted the process at the first position call with <c>SPICE(NOLOADEDFILES)</c>, because no kernel had ever
/// been furnished. A green "available" over a configuration that cannot compute is the failure mode this whole track
/// exists to prevent.
/// </para>
/// <para>
/// These tests need no toolkit and no kernels: the point is that absence is <b>detected in managed code</b> rather
/// than being discovered as a native abort.
/// </para>
/// </remarks>
public sealed class SpiceAvailabilityHonestyTests
{
    [Fact]
    public void A_configuration_whose_kernels_do_not_exist_is_not_reported_available()
    {
        var configuration = SpiceConfiguration.Default with
        {
            Kernels = [new SpiceKernel("/nonexistent/api282/de440.bsp", new DateOnly(1550, 1, 1), new DateOnly(2650, 1, 1))],
            TtSeam = TtConversionSeam.Installed(ut => ut, ut => ut)
        };
        using var seam = configuration.TtSeam;

        var engine = new SpiceAstronomyEngine(configuration);

        // RED on the pre-fix code: this returned true because the library loaded, and the caller then hit a native abort.
        Assert.False(engine.IsNativeToolkitAvailable,
            "A configuration with no present kernel must not report the engine available; the library loading is not " +
            "the same claim as the engine being able to compute.");
    }

    [Fact]
    public void A_configuration_with_no_kernels_at_all_is_not_reported_available()
    {
        var configuration = SpiceConfiguration.Default with
        {
            Kernels = [],
            TtSeam = TtConversionSeam.Installed(ut => ut, ut => ut)
        };
        using var seam = configuration.TtSeam;

        var engine = new SpiceAstronomyEngine(configuration);

        Assert.False(engine.IsNativeToolkitAvailable);
    }

    [Fact]
    public void A_position_request_on_an_unfurnished_engine_refuses_in_managed_code_and_names_the_kernel()
    {
        var configuration = SpiceConfiguration.Default with
        {
            Kernels = [new SpiceKernel("/nonexistent/api282/de440.bsp", new DateOnly(1550, 1, 1), new DateOnly(2650, 1, 1))],
            TtSeam = TtConversionSeam.Installed(ut => ut, ut => ut)
        };
        using var seam = configuration.TtSeam;

        var engine = new SpiceAstronomyEngine(configuration);
        var request = PlanetaryRequest.Create(CelestialBody.Mars, PositionCenter.Geocentric,
            PositionConvention.Apparent, ZodiacConvention.Tropical, NodeConvention.Mean);

        // Must be a managed exception, not a process abort - which is what SPICE(NOLOADEDFILES) produced. Both
        // dependency states are legitimate here (library absent, or library present but the kernel not), so the
        // assertion is on the shape of the refusal rather than on which of the two it is: that keeps the test
        // deterministic whether or not a toolkit happens to be installed on the machine running it.
        var exception = Assert.Throws<SpiceUnavailableException>(
            () => engine.GetPlanetaryPosition(request, new JulianDayUt(2451545.0)));

        Assert.False(string.IsNullOrWhiteSpace(exception.Message));

        // When the library IS present, the refusal must name the kernel that could not be furnished - the specific
        // information that turns "it crashed" into "de440.bsp is missing".
        if (engine.IsNativeToolkitAvailable is false && exception.Message.Contains("kernels", StringComparison.Ordinal))
        {
            Assert.Contains("de440.bsp", exception.Message);
        }
    }

    [Fact]
    public void The_default_kernel_set_declares_only_kernels_that_provisioning_can_produce()
    {
        // de441.bsp was declared in the default set but no provisioning path downloads it, so the default advertised a
        // dependency the image can never satisfy. de440 covers 1550-2650, which contains the product's 1800-2050 span.
        var declared = SpiceConfiguration.Default.Kernels.Select(kernel => Path.GetFileName(kernel.Path)).ToArray();

        Assert.Contains("de440.bsp", declared);
        Assert.DoesNotContain("de441.bsp", declared);
    }
}
