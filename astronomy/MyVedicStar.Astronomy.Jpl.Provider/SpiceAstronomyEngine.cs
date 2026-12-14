using MyVedicStar.Astronomy.Core;

namespace MyVedicStar.Astronomy.Jpl.Provider;

/// <summary>
/// Astronomy engine backed by NAIF CSPICE and JPL DE440/DE441 kernels.
/// </summary>
/// <remarks>
/// This provider never fabricates a position. If the native toolkit or a kernel is not present, every calculation
/// raises <see cref="SpiceUnavailableException"/>: a dependency failure a host can surface as 503, not a quiet
/// degradation to a different numerical route (owner decision D1).
/// </remarks>
public sealed class SpiceAstronomyEngine : IAstronomyEngine
{
    private readonly SpiceConfiguration _configuration;
    private readonly Lazy<SpiceAvailability> _availability;

    public SpiceAstronomyEngine(SpiceConfiguration configuration)
    {
        _configuration = configuration ?? throw new ArgumentNullException(nameof(configuration));
        // Furnishing happens HERE, once, behind the same Lazy as the probe. A construction that cannot furnish
        // produces an engine that reports itself unavailable rather than one that appears ready and then throws
        // SPICE(NOLOADEDFILES) on first use.
        _availability = new Lazy<SpiceAvailability>(FurnishAndProbe, LazyThreadSafetyMode.ExecutionAndPublication);
    }

    public SpiceConfiguration Configuration => _configuration;

    /// <summary>
/// True only when the native library LOADED **and** at least one SPK kernel was furnished into it.
/// </summary>
/// <remarks>
/// <para>
/// api#282: this used to report only that <c>libcspice</c> loaded. A host could therefore be told the toolkit
/// was available and then have every position call die with <c>SPICE(NOLOADEDFILES)</c> - a green signal
/// observing the wrong property. "Available" now means "can compute", which is the only reading a caller
/// can act on.
/// </para>
/// <para>
/// The two reasons for absence stay distinguishable through <see cref="UnavailabilityReason"/> rather than
/// collapsing into one false: "the library is not on this host" and "the library is here but no kernel was
/// furnished" have different remedies (install vs mount).
/// </para>
/// </remarks>
public bool IsNativeToolkitAvailable => _availability.Value.IsAvailable;

/// <summary>Why the engine cannot compute, or null when it can.</summary>
public SpiceUnavailability? UnavailabilityReason => _availability.Value.Reason;

    public AstronomyResult GetPositions(JulianDayUt time, AstronomySettings settings) =>
        GetPositions(time, settings, AstronomyCapabilities.SupportedBodies);

    public AstronomyResult GetPositions(JulianDayUt time, AstronomySettings settings,
        IReadOnlyCollection<CelestialBody> bodies)
    {
        ArgumentNullException.ThrowIfNull(settings);
        ArgumentNullException.ThrowIfNull(bodies);
        if (!time.IsFinite) throw new ArgumentOutOfRangeException(nameof(time), "Julian Day must be finite.");
        if (bodies.Count == 0)
            throw new ArgumentException("At least one body must be requested.", nameof(bodies));
        foreach (var body in bodies)
            if (!AstronomyCapabilities.IsSupportedBody(body))
                throw new AstronomyNotSupportedException($"Body '{body}' is not supported by this engine.");

        EnsureAvailable();
        throw new NotImplementedException(
            "The rich IAstronomyEngine surface is completed in AST-04/AST-05. Use "
            + nameof(GetPlanetaryPositions) + " for the FR-02 planetary surface delivered by AST-02.");
    }

    /// <summary>
    /// Computes one body under an explicitly framed request (FR-02). Every frame axis comes from the request, never
    /// from ambient configuration.
    /// </summary>
    public PlanetaryPosition GetPlanetaryPosition(PlanetaryRequest request, JulianDayUt time)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (!time.IsFinite) throw new ArgumentOutOfRangeException(nameof(time), "Julian Day must be finite.");
        EnsureAvailable();

        var seam = _configuration.TtSeam
            ?? throw new SpiceUnavailableException(
                "No TT conversion seam is configured, so the UTC->TT step of the SPICE time chain cannot run. "
                + "Refusing rather than assuming delta-T is zero. "
                + "NOTE: this is a CONFIGURATION gap, not a missing toolkit - the native library is"
                + (IsNativeToolkitAvailable ? " present" : " absent")
                + ", so a caller can tell the two dependency failures apart.");

        // Convention mapping is a pure, separately tested concern (SpiceConventions). Nothing in this method chooses
        // a frame, a time scale or an aberration argument: it applies the ones the conventions document fixes.
        var target = SpiceConventions.TargetName(request.Body);
        var observer = SpiceConventions.ObserverName(request.Center);
        var abcorr = SpiceConventions.AberrationCorrection(request.Convention);
        var et = SpiceConventions.EphemerisSeconds(new UtInstant(time.Value), seam);

        // A pinned buffer, because CSPICE writes SpiceDouble state[6] through the pointer it is given. The array
        // must not move while the native call runs.
        var state = new double[6];
        try
        {
            unsafe
            {
                fixed (double* statePtr = state)
                {
                    SpiceNative.spkezr_c(target, et, SpiceConventions.Frame, abcorr, observer, statePtr,
                        out var lightTime);
                    _ = lightTime;
                }
            }
        }
        catch (Exception ex) when (ex is not SpiceUnavailableException)
        {
            // CSPICE signals failure by aborting into its error handler; a managed exception here is the harness
            // having caught it. Surface it as the typed dependency failure rather than an opaque runtime error.
            throw new SpiceUnavailableException($"CSPICE spkezr failed for target '{target}': {ex.Message}", ex);
        }

        var (lonJ2000, latJ2000) = SpiceConventions.ToJ2000Ecliptic(state[0], state[1], state[2]);
        var jdTt = new UtInstant(time.Value).ToTerrestrialTime(seam).JulianDay;
        var lonOfDate = lonJ2000 + (SpiceConventions.PrecessionArcseconds(jdTt) / 3600.0);
        if (lonOfDate < 0) lonOfDate += 360.0;
        if (lonOfDate >= 360.0) lonOfDate -= 360.0;

        var radius = Math.Sqrt((state[0] * state[0]) + (state[1] * state[1]) + (state[2] * state[2]));

        // SIDEREAL IS NOT APPLIED HERE. A sidereal longitude needs the ayanamsa, which is a product concern that this
        // provider does not own. Returning a tropical longitude under a sidereal request would be a silent wrong
        // answer, so the request is refused rather than silently downgraded.
        if (request.Zodiac == ZodiacConvention.Sidereal)
            throw new AstronomyNotSupportedException(
                "The SPICE provider returns tropical ecliptic-of-date longitudes; sidereal conversion is applied "
                + "by the caller's ayanamsa, not here. Refusing rather than returning a tropical number as sidereal.");

        return new PlanetaryPosition(
            request.Body, request.Center, request.Convention, request.Zodiac,
            lonOfDate, latJ2000, radius / SpiceConventions.AstronomicalUnitKm,
            SpeedDegreesPerDay: double.NaN,
            IsRetrograde: false,
            request.NodeConvention, request.Ayanamsa);
    }

    public IReadOnlyList<PlanetaryPosition> GetPlanetaryPositions(IReadOnlyCollection<PlanetaryRequest> requests,
        JulianDayUt time)
    {
        ArgumentNullException.ThrowIfNull(requests);
        return requests.Select(request => GetPlanetaryPosition(request, time)).ToArray();
    }

    public AstronomyCapabilityReport GetCapabilities() => AstronomyCapabilities.Report();

    /// <summary>
    /// Tropical longitude of one body at a Julian Day UT, mean equinox of date - the shape the product's
    /// <c>IEphemeris</c> port needs (FR-06, AST-12 #77).
    /// </summary>
    /// <remarks>
    /// This adds no second calculation route: it asks the same FR-02 planetary surface that AST-02 delivered
    /// (<see cref="GetPlanetaryPosition"/>), so when those numerics arrive the port changes with them. A body the
    /// engine does not support raises <see cref="AstronomyNotSupportedException"/> through that call; nothing is
    /// approximated or substituted (D1).
    /// </remarks>
    public double GetTropicalLongitude(CelestialBody body, double julianDayUt)
    {
        var position = GetPlanetaryPosition(
            PlanetaryRequest.Create(body, PositionCenter.Geocentric, PositionConvention.Apparent,
                ZodiacConvention.Tropical, NodeConvention.Mean),
            new JulianDayUt(julianDayUt));
        return position.LongitudeDegrees;
    }


    /// <summary>
    /// Provenance for a result. The toolkit version is the one the image reports; when the host reports nothing this
    /// returns null rather than a constant, so the FR-08 inventory claim stays falsifiable (architect note 2).
    /// </summary>
    public AstronomyProvenance DescribeProvenance(AstronomySettings settings, double deltaTSeconds) => new(
        EngineVersion: "mvs-astronomy-spice-0.2.0",
        EphemerisSource: _configuration.ToolkitSource,
        KernelIdentifier: string.Join(';', _configuration.Kernels.Select(k => k.Path)),
        DeltaTSeconds: deltaTSeconds,
        NodeConvention: settings.NodeConvention,
        Ayanamsa: settings.Ayanamsa,
        Zodiac: settings.Zodiac);

    /// <summary>
    /// Verifies that the toolkit version actually present matches the version the FR-08 inventory claims. A mismatch
    /// is an error, not a warning: an unverifiable licence claim is exactly what FR-08 exists to prevent.
    /// </summary>
    public void VerifyToolkitMatchesInventory(string inventoryToolkitVersion)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(inventoryToolkitVersion);
        if (_configuration.ReportedToolkitVersion is null)
            throw new SpiceUnavailableException(
                "The host did not report a CSPICE toolkit version, so the FR-08 inventory claim cannot be verified. "
                + "Provide SpiceConfiguration.ReportedToolkitVersion from the image.");
        if (!string.Equals(_configuration.ReportedToolkitVersion, inventoryToolkitVersion, StringComparison.Ordinal))
            throw new SpiceUnavailableException(
                $"The image reports CSPICE '{_configuration.ReportedToolkitVersion}' but the FR-08 inventory claims "
                + $"'{inventoryToolkitVersion}'. Update the inventory or the image; they must agree.");
    }

    /// <summary>
    /// Refuses a date the engine cannot actually serve. Uses the single serviceability gate, so it can never accept a
    /// date that <see cref="AstronomyCapabilities.IsSupportedDate"/> would reject or vice versa (issue #83).
    /// </summary>
    public void EnsureDateIsCovered(DateOnly date)
    {
        if (_configuration.IsServiceable(date)) return;

        // Say which gate refused, so a caller can tell a policy floor from a missing kernel.
        var reason = !AstronomyCapabilities.IsSupportedDate(date)
            ? "outside the product's supported span"
            : "not covered by any declared ephemeris kernel";
        throw new AstronomyNotSupportedException(
            $"{date:yyyy-MM-dd} is {reason}. The supported span is the intersection of the product floor and the "
            + "mounted kernel coverage, derived from configuration rather than asserted.");
    }

    private void EnsureAvailable()
    {
        if (!_availability.Value.IsAvailable)
            throw new SpiceUnavailableException(_availability.Value.Reason!.Value.Message);
    }

    /// <summary>
    /// Loads the native library, furnishes every configured kernel, and reports whether the engine can compute.
    /// </summary>
    /// <remarks>
    /// <para>
    /// api#282. Three distinct failures are reported separately, because they have three different remedies and a
    /// caller cannot act on a single boolean:
    /// </para>
    /// <list type="number">
    /// <item><see cref="SpiceUnavailabilityKind.LibraryMissing"/> - install the toolkit.</item>
    /// <item><see cref="SpiceUnavailabilityKind.KernelMissing"/> - mount the named kernel.</item>
    /// <item><see cref="SpiceUnavailabilityKind.NoEphemerisFurnished"/> - the library loaded but no SPK was furnished</item>
    /// </list>
    /// <para>
    /// A declared kernel that is absent is a <b>refusal that names it</b>, never a skip: "loaded 2 of 4 kernels" is
    /// a silent partial of exactly the kind this project keeps finding. Non-ephemeris kernels (leap seconds, planetary
    /// constants) are furnished too, but do not count toward the SPK condition - they cannot answer a position query on
    /// their own.
    /// </para>
    /// </remarks>
    private SpiceAvailability FurnishAndProbe()
    {
        // Probe first with a call that CANNOT abort. The previous probe called unload_c("") - an empty kernel name -
        // which CSPICE treats as SPICE(EMPTYSTRING) and, with the default error action, terminates the process.
        // Measured: a correctly built libcspice.so made the test host crash on the very call meant to detect it.
        // tkvrsn_c takes no state and no file name, so a missing library raises DllNotFoundException here.
        string? version;
        try
        {
            version = System.Runtime.InteropServices.Marshal.PtrToStringUTF8(SpiceNative.tkvrsn_c("TOOLKIT"));
        }
        catch (DllNotFoundException)
        {
            return SpiceAvailability.Unavailable(new SpiceUnavailability(
                SpiceUnavailabilityKind.LibraryMissing,
                0,
                $"The native SPICE toolkit ('{SpiceNative.LibraryName}') could not be loaded. The container image "
                + "must supply it; this engine never downloads a toolkit or kernel at run time."));
        }
        catch (EntryPointNotFoundException)
        {
            return SpiceAvailability.Unavailable(new SpiceUnavailability(
                SpiceUnavailabilityKind.LibraryMissing, 0,
                $"The native SPICE library loaded but does not export tkvrsn_c; it is not a usable CSPICE build."));
        }
        catch (BadImageFormatException)
        {
            return SpiceAvailability.Unavailable(new SpiceUnavailability(
                SpiceUnavailabilityKind.LibraryMissing, 0,
                "The native SPICE library is present but cannot be loaded by this process (architecture or ABI mismatch)."));
        }

        if (string.IsNullOrEmpty(version))
        {
            return SpiceAvailability.Unavailable(new SpiceUnavailability(
                SpiceUnavailabilityKind.LibraryMissing, 0,
                "The native SPICE library responded with an empty toolkit version, so it is not trusted as available."));
        }

        // Furnish. Every declared kernel must exist; a missing one names itself and refuses.
        var furnished = 0;
        var ephemerisFurnished = 0;
        foreach (var kernel in _configuration.Kernels)
        {
            if (!File.Exists(kernel.Path))
            {
                return SpiceAvailability.Unavailable(new SpiceUnavailability(
                    SpiceUnavailabilityKind.KernelMissing, furnished,
                    $"The SPICE kernel '{kernel.Path}' is declared but not present on this host. Refusing rather than "
                    + $"furnishing the remaining {_configuration.Kernels.Count - furnished} kernel(s): a partial kernel "
                    + "set computes some bodies and not others, which is a silent partial."));
            }

            try
            {
                SpiceNative.furnsh_c(kernel.Path);
                furnished++;
                if (kernel.CoverageFrom is not null && kernel.CoverageTo is not null) ephemerisFurnished++;
            }
            catch (Exception ex) when (ex is not SpiceUnavailableException)
            {
                return SpiceAvailability.Unavailable(new SpiceUnavailability(
                    SpiceUnavailabilityKind.KernelMissing, furnished,
                    $"CSPICE refused to furnish the kernel '{kernel.Path}': {ex.Message}"));
            }
        }

        if (ephemerisFurnished == 0)
        {
            // The library loaded and every declared file was furnished, but nothing here can answer a position
            // query. This is the exact state that used to report IsNativeToolkitAvailable = true.
            return SpiceAvailability.Unavailable(new SpiceUnavailability(
                SpiceUnavailabilityKind.NoEphemerisFurnished, furnished,
                "The SPICE toolkit loaded but no SPK ephemeris kernel was furnished, so no planetary position can be "
                + "computed. A toolkit that loads is not a toolkit that can compute."));
        }

        return SpiceAvailability.Available(version!, furnished);
    }
}
