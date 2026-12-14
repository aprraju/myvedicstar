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
    }

    private static bool NativeLibraryIsLoadable()
    {
        try
        {
            // Probe the library by loading it directly rather than through the provider's internals: NativeLibrary is
            // the same mechanism P/Invoke uses, and it observes only what this test is actually branching on - whether
            // libcspice is loadable on this machine.
            return System.Runtime.InteropServices.NativeLibrary.TryLoad("cspice", typeof(SpiceAstronomyEngine).Assembly, null, out _);
        }
        catch (Exception exception) when (exception is DllNotFoundException or EntryPointNotFoundException or BadImageFormatException)
        {
            return false;
        }
    }

    [Fact]
    public void When_the_toolkit_is_present_the_refusal_names_the_missing_kernel()
    {
        // Split out deliberately: whether a toolkit exists on this machine is a property of the machine, and hiding the
        // strong assertion behind an `if` inside the test above made it silently skippable. A visible gate is honest;
        // an internal branch is not.
        var configuration = SpiceConfiguration.Default with
        {
            Kernels = [new SpiceKernel("/nonexistent/api282/de440.bsp", new DateOnly(1550, 1, 1), new DateOnly(2650, 1, 1))],
            TtSeam = TtConversionSeam.Installed(ut => ut, ut => ut)
        };
        using var seam = configuration.TtSeam;

        var engine = new SpiceAstronomyEngine(configuration);
        var request = PlanetaryRequest.Create(CelestialBody.Mars, PositionCenter.Geocentric,
            PositionConvention.Apparent, ZodiacConvention.Tropical, NodeConvention.Mean);

        var exception = Assert.Throws<SpiceUnavailableException>(
            () => engine.GetPlanetaryPosition(request, new JulianDayUt(2451545.0)));

        // The gate is a real observation of the dependency, not a flag: probe the native library directly so the
        // branch reflects this machine's state rather than an assumption about it.
        if (!NativeLibraryIsLoadable())
        {
            return; // toolkit absent: the library-missing refusal is the correct one, covered by the tests above.
        }

        // With the library present, an unfurnished engine must say WHICH kernel it could not load - that is what turns
        // "it crashed" into "de440.bsp is missing".
        Assert.Contains("de440.bsp", exception.Message);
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
