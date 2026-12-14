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
    private readonly Lazy<KernelLoadOutcome> _kernels;

    public SpiceAstronomyEngine(SpiceConfiguration configuration)
    {
        _configuration = configuration ?? throw new ArgumentNullException(nameof(configuration));
        // Furnishing happens once, on first use, under the same latch as the library probe: the two are one decision.
        // A configuration whose library loads but whose kernels were never furnished CANNOT compute - reporting it as
        // available was the defect (api#282): the probe observed the wrong property and sent callers into a native
        // abort instead of a managed refusal.
        _kernels = new Lazy<KernelLoadOutcome>(LoadKernels, LazyThreadSafetyMode.ExecutionAndPublication);
    }

    public SpiceConfiguration Configuration => _configuration;

    /// <summary>
    /// True only when the native library loaded <b>and</b> every configured kernel was furnished.
    /// </summary>
    /// <remarks>
    /// "The library loaded" is not the same claim as "this engine can compute": CSPICE aborts the process on a position
    /// call with no SPK file loaded (SPICE(NOLOADEDFILES)). The probe therefore covers the whole dependency, not the
    /// first half of it.
    /// </remarks>
    public bool IsNativeToolkitAvailable => _kernels.Value.Available;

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

        var state = new double[6];
        SpiceNative.reset_c();
        try
        {
            SpiceNative.spkezr_c(target, et, SpiceConventions.Frame, abcorr, observer, state, out var lightTime);
            _ = lightTime;
        }
        catch (Exception ex) when (ex is not SpiceUnavailableException)
        {
            throw new SpiceUnavailableException($"CSPICE spkezr failed for target '{target}': {ex.Message}", ex);
        }

        // With erract_c set to RETURN, an error comes back as trapped state rather than an exception - the previous
        // catch below could never fire because CSPICE aborted the process first. Checking failed_c() is what turns
        // "this epoch is not in kernel coverage" into a value a caller can handle (api#282).
        if (SpiceNative.failed_c())
        {
            SpiceNative.reset_c();
            throw new SpiceUnavailableException(
                $"CSPICE reported an error computing target '{target}' at ephemeris epoch {et:F3}s past J2000 "
                + $"(centre '{request.Center}', convention '{request.Convention}'). A common cause is that the epoch "
                + "falls outside the loaded kernel's coverage, or the requested body is absent from it.");
        }

        var (lonJ2000, latJ2000) = SpiceConventions.ToJ2000Ecliptic(state[0], state[1], state[2]);
        var jdTt = new UtInstant(time.Value).ToTerrestrialTime(seam).JulianDay;
        // Precession AND nutation: the reference is ObsEcLon, which is apparent ecliptic-of-date. Applying precession
        // alone left a ±17" nutation-in-longitude gap that oscillates on the 18.6-year lunar-node cycle - the exact
        // signed residual pattern measured across the seven validation epochs (api#282).
        var lonOfDate = lonJ2000
                        + (SpiceConventions.PrecessionArcseconds(jdTt) / 3600.0)
                        + SpiceConventions.NutationInLongitudeDegrees(jdTt);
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
            NodeConvention: request.NodeConvention,
            Ayanamsa: request.Ayanamsa,
            TargetUsed: target,
            IsBarycentric: SpiceConventions.RequestsBarycentre(request.Body));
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
        var outcome = _kernels.Value;

        if (outcome.LibraryMissing)
            throw new SpiceUnavailableException(
                $"The native SPICE toolkit ('{SpiceNative.LibraryName}') could not be loaded. The container image must "
                + "supply it; this engine never downloads a toolkit or kernel at run time.");

        if (outcome.Failures.Count > 0)
            // Name every kernel that could not be furnished. A silent skip here is how "the toolkit loaded" used to
            // pass for "this engine can compute" (api#282): the next call would abort natively with NOLOADEDFILES.
            throw new SpiceUnavailableException(
                "The native SPICE toolkit loaded, but these configured kernels could not be furnished: "
                + string.Join("; ", outcome.Failures)
                + ". Refusing to compute rather than continuing without them - CSPICE aborts the process on a "
                + "position call with no SPK file loaded.");

        if (outcome.Furnished.Count == 0)
            throw new SpiceUnavailableException(
                "No kernels are configured, so no ephemeris is loaded. CSPICE aborts a position call with no SPK file "
                + "loaded (SPICE(NOLOADEDFILES)); refusing in managed code instead.");
    }

    /// <summary>Result of one attempt to make the native toolkit usable with the configured kernels.</summary>
    private sealed record KernelLoadOutcome(
        IReadOnlyList<string> Furnished,
        IReadOnlyList<string> Failures,
        bool LibraryMissing)
    {
        /// <summary>Usable means: library present, nothing failed, and at least one kernel is loaded.</summary>
        public bool Available => !LibraryMissing && Failures.Count == 0 && Furnished.Count > 0;
    }

    /// <summary>
    /// Loads the native library and furnishes every configured kernel, once.
    /// </summary>
    /// <remarks>
    /// <para>
    /// The order matters: prove the library loads with a call that cannot abort (<c>tkvrsn_c</c>), then furnish. The
    /// previous version stopped after the first step and reported the engine available - which is true of the library
    /// and false of the engine, and only surfaced as a native abort at the first position call.
    /// </para>
    /// <para>
    /// A kernel that is configured but absent is recorded as a failure, never skipped: skipping is indistinguishable
    /// from working until a caller asks for a body only that kernel covers.
    /// </para>
    /// </remarks>
    private KernelLoadOutcome LoadKernels()
    {
        if (!ProbeNativeLibrary())
        {
            return new KernelLoadOutcome([], [], LibraryMissing: true);
        }

        var furnished = new List<string>();
        var failures = new List<string>();

        // CSPICE aborts the process by default on any toolkit error, which turns "this epoch is not covered" into a
        // crash the caller cannot catch. RETURN + silent reports make the failure observable in managed code, where it
        // can be reported as data rather than as a dead host (api#282).
        try
        {
            SpiceNative.erract_c("SET", 5, "RETURN");
            SpiceNative.errprt_c("SET", 5, "NONE");
        }
        catch (EntryPointNotFoundException)
        {
            // An older toolkit without the error-control exports: bear with the old behaviour rather than failing to
            // construct. Recorded so it is not silent.
            failures.Add("(toolkit lacks erract_c/errprt_c; errors will abort the process)");
        }

        foreach (var kernel in _configuration.Kernels)
        {
            try
            {
                if (!File.Exists(kernel.Path))
                {
                    failures.Add($"{kernel.Path} (not present)");
                    continue;
                }

                SpiceNative.furnsh_c(kernel.Path);
                furnished.Add(kernel.Path);
            }
            catch (DllNotFoundException)
            {
                return new KernelLoadOutcome([], [], LibraryMissing: true);
            }
            catch (Exception exception)
            {
                failures.Add($"{kernel.Path} ({exception.GetType().Name})");
            }
        }

        return new KernelLoadOutcome(furnished, failures, LibraryMissing: false);
    }

    private static bool ProbeNativeLibrary()
    {
        try
        {
            // Probe with a call that CANNOT abort. The previous probe called unload_c("") - an empty kernel name - which
            // CSPICE treats as a SPICE(EMPTYSTRING) error and, with the default error action, terminates the process.
            // Measured: a correctly built libcspice.so made the test host crash on the very call meant to detect it.
            // An availability probe must never be able to kill the host it is probing.
            //
            // Pointer, not string: see the marshalling note in SpiceNative. Reading it is enough to prove the library
            // loaded and exported the symbol; nothing is freed because CSPICE owns the buffer.
            var version = System.Runtime.InteropServices.Marshal.PtrToStringUTF8(SpiceNative.tkvrsn_c("TOOLKIT"));
            return !string.IsNullOrEmpty(version);
        }
        catch (DllNotFoundException) { return false; }
        catch (EntryPointNotFoundException) { return false; }
        catch (BadImageFormatException) { return false; }
    }
}
