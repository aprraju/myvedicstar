namespace MyVedicStar.Astronomy.Jpl.Provider;

/// <summary>
/// Why a <see cref="SpiceAstronomyEngine"/> cannot compute, when it cannot.
/// </summary>
/// <remarks>
/// api#282. These are separate members rather than one boolean because they have separate remedies and because
/// collapsing them is how "the toolkit is installed" came to be mistaken for "the engine works".
/// </remarks>
public enum SpiceUnavailabilityKind
{
    /// <summary>The native library could not be loaded at all. Remedy: install/provide the toolkit.</summary>
    LibraryMissing,

    /// <summary>A declared kernel is absent and furnishing was refused. Remedy: mount the named file.</summary>
    KernelMissing,

    /// <summary>The library loaded and every declared file was furnished, but none of them is an SPK ephemeris.
    /// Remedy: declare and mount an ephemeris kernel (e.g. de440.bsp).</summary>
    NoEphemerisFurnished
}

/// <summary>One reason the engine cannot compute, carrying the message a caller can surface verbatim.</summary>
/// <param name="Kind">Which failure this is.</param>
/// <param name="KernelsFurnished">How many kernels were furnished before the failure, so a partial is visible.</param>
/// <param name="Message">The explanation to show. Never contains a token, a path from a secret store, or a value.</param>
public readonly record struct SpiceUnavailability(
    SpiceUnavailabilityKind Kind,
    int KernelsFurnished,
    string Message);

/// <summary>The outcome of construction: either the engine can compute, or it can say precisely why not.</summary>
/// <param name="IsAvailable">True only when the library loaded <b>and</b> at least one SPK was furnished.</param>
/// <param name="ToolkitVersion">The version CSPICE reported, when it reported one.</param>
/// <param name="KernelsFurnished">How many kernels are furnished into this process.</param>
/// <param name="Reason">Why the engine cannot compute; null when it can.</param>
public readonly record struct SpiceAvailability(
    bool IsAvailable,
    string? ToolkitVersion,
    int KernelsFurnished,
    SpiceUnavailability? Reason)
{
    /// <summary>An engine that can compute.</summary>
    public static SpiceAvailability Available(string toolkitVersion, int kernelsFurnished) =>
        new(true, toolkitVersion, kernelsFurnished, null);

    /// <summary>An engine that cannot compute, with the reason named.</summary>
    public static SpiceAvailability Unavailable(SpiceUnavailability reason) =>
        new(false, null, reason.KernelsFurnished, reason);
}
