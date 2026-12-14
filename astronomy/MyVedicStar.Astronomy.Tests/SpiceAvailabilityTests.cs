using MyVedicStar.Astronomy.Jpl.Provider;

namespace MyVedicStar.Astronomy.Tests;

/// <summary>
/// api#282: availability must mean "can compute", not "the library loaded".
/// </summary>
/// <remarks>
/// <para>
/// The defect these tests pin is a green signal observing the wrong property: <c>IsNativeToolkitAvailable</c>
/// returned true for a host where every position call then died with <c>SPICE(NOLOADEDFILES)</c> because no kernel
/// had been furnished. A probe that has only ever been observed true is that defect restated, so the central test
/// here makes it return <b>false</b> deliberately.
/// </para>
/// <para>
/// These tests need the native toolkit. Where it is absent they are skipped <b>and say so</b> - a skip is reported
/// as not-executed, never as passed.
/// </para>
/// </remarks>
public sealed class SpiceAvailabilityTests
{
    /// <summary>
    /// Whether the native library is loadable, determined WITHOUT touching SpiceNative (which is internal):
    /// an engine with no kernels declared reports LibraryMissing when the library is absent and
    /// NoEphemerisFurnished when it is present. That single observation tells the two apart, so the tests below
    /// can skip honestly instead of asserting into a missing dependency.
    /// </summary>
    private static bool NativeToolkitPresent()
    {
        try
        {
            var probe = new SpiceAstronomyEngine(SpiceConfiguration.Default with { Kernels = [] });
            return probe.IsNativeToolkitAvailable ||
                   probe.UnavailabilityReason!.Value.Kind == SpiceUnavailabilityKind.NoEphemerisFurnished;
        }
        catch (Exception)
        {
            return false;
        }
    }

    /// <summary>
    /// The core regression: the library IS present, but the configuration names kernels that do not exist, so the
    /// engine must report <b>false</b> and name the missing kernel. On the pre-fix code this returned true.
    /// </summary>
    [SkippableFact]
    public void Availability_is_false_when_the_library_loads_but_no_kernel_can_be_furnished()
    {
        Skip.IfNot(NativeToolkitPresent(), "native CSPICE absent: this test is NOT EXECUTED, not passed");

        var configuration = SpiceConfiguration.Default with
        {
            Kernels = [new SpiceKernel("/nonexistent/definitely-not-a-kernel.bsp",
                new DateOnly(1550, 1, 1), new DateOnly(2650, 1, 1))]
        };

        var engine = new SpiceAstronomyEngine(configuration);

        Assert.False(engine.IsNativeToolkitAvailable,
            "the library loaded but nothing could be furnished, so the engine cannot compute and must not claim it can");
        Assert.NotNull(engine.UnavailabilityReason);
        Assert.Equal(SpiceUnavailabilityKind.KernelMissing, engine.UnavailabilityReason!.Value.Kind);
        // It must name the kernel it could not find, not fail anonymously.
        Assert.Contains("definitely-not-a-kernel.bsp", engine.UnavailabilityReason!.Value.Message, StringComparison.Ordinal);
    }

    /// <summary>
    /// With no kernels declared at all, the library still loads - and the engine still must not claim availability.
    /// This is the {\"loaded 0 of 0\"} state that reads as success to a loader-only probe.
    /// </summary>
    [SkippableFact]
    public void Availability_is_false_with_no_kernels_declared()
    {
        Skip.IfNot(NativeToolkitPresent(), "native CSPICE absent: NOT EXECUTED, not passed");

        var configuration = SpiceConfiguration.Default with { Kernels = [] };
        var engine = new SpiceAstronomyEngine(configuration);

        Assert.False(engine.IsNativeToolkitAvailable);
        Assert.Equal(SpiceUnavailabilityKind.NoEphemerisFurnished, engine.UnavailabilityReason!.Value.Kind);
    }

    /// <summary>
    /// The positive case, so the above is not "always false": a real kernel set reports available and furnishes all
    /// of them.
    /// </summary>
    [SkippableFact]
    public void Availability_is_true_when_a_real_ephemeris_is_furnished()
    {
        Skip.IfNot(NativeToolkitPresent(), "native CSPICE absent: NOT EXECUTED, not passed");

        var kernel = Environment.GetEnvironmentVariable("MVS_SPICE_KERNEL_PATH");
        Skip.If(string.IsNullOrEmpty(kernel) || !System.IO.File.Exists(kernel),
            "MVS_SPICE_KERNEL_PATH not set: the real-kernel case is NOT EXECUTED, not passed");

        var configuration = SpiceConfiguration.Default with
        {
            Kernels = [new SpiceKernel(kernel!, new DateOnly(1550, 1, 1), new DateOnly(2650, 1, 1))]
        };

        var engine = new SpiceAstronomyEngine(configuration);
        Assert.True(engine.IsNativeToolkitAvailable);
        Assert.Null(engine.UnavailabilityReason);
    }
}
