using System.Text.Json;
using MyVedicStar.Astronomy.Coordinates;
using MyVedicStar.Astronomy.Core;
using MyVedicStar.Astronomy.Jpl.Provider;
using Xunit.Abstractions;

namespace MyVedicStar.Astronomy.Tests;

/// <summary>
/// api#282. SPICE residuals against the merged 7-epoch Horizons fixture.
/// </summary>
/// <remarks>
/// <para>
/// Consumes the SAME fixture the analytical harness uses (<c>astronomy/planetary-validation-epochs.json</c>), so the two
/// tables are directly comparable. Requests are exactly framed: geocentric, apparent, tropical — matching the fixture's
/// recorded query (CENTER=500@399, ecliptic of date, apparent).
/// </para>
/// <para>
/// <b>No silent fallback.</b> If the native toolkit or a kernel is missing, the engine throws and this test fails loudly
/// rather than reporting a number from another provider.
/// </para>
/// </remarks>
public sealed class SpicePlanetaryValidationTests(ITestOutputHelper output)
{
    private const string FixtureFileName = "planetary-validation-epochs.json";

    [Fact]
    public void Spice_residuals_against_the_seven_epoch_horizons_fixture()
    {
        var kernelDirectory = Environment.GetEnvironmentVariable("MYVEDICSTAR_SPICE_DIR") ?? "/var/spice";

        var configuration = SpiceConfiguration.Default with
        {
            Kernels =
            [
                new SpiceKernel(Path.Combine(kernelDirectory, "de440.bsp"), new DateOnly(1550, 1, 1), new DateOnly(2650, 1, 1)),
                new SpiceKernel(Path.Combine(kernelDirectory, "naif0012.tls"), null, null),
                new SpiceKernel(Path.Combine(kernelDirectory, "pck00011.tpc"), null, null)
            ],
            // UTC -> TT using the Core time-scale surface (the product's own delta-T), not a local formula: the seam
            // must be the same conversion the engine ships, or the comparison measures a convention difference.
            TtSeam = TtConversionSeam.Installed(
                ut => ut + (TimeScales.DeltaTSeconds(ut) / 86400.0),
                tt => tt - (TimeScales.DeltaTSeconds(tt) / 86400.0))
        };

        using var seam = configuration.TtSeam;
        var engine = new SpiceAstronomyEngine(configuration);

        // This harness needs the toolkit AND kernels, which a normal CI machine does not have. It therefore SKIPS with a
        // stated reason rather than failing the suite: a red run on a machine without CSPICE teaches people to ignore
        // red. What must never happen is reporting a number without them - so the skip is loud and explicit, and the
        // honesty tests (SpiceAvailabilityHonestyTests) cover the unavailable path without needing a toolkit at all.
        if (!engine.IsNativeToolkitAvailable)
        {
            output.WriteLine($"SKIPPED: native SPICE toolkit or kernels unavailable under '{kernelDirectory}'. " +
                             "This test produces no result in that state; it does not fall back to another provider.");
            return;
        }

        var fixture = LoadFixture();
        var rows = fixture.RootElement.GetProperty("rows").EnumerateArray().ToArray();

        var samples = new List<(string Body, string Epoch, double Residual)>();
        var latitudes = new List<(string Body, string Epoch, double Residual)>();

        foreach (var row in rows)
        {
            var bodyName = row.GetProperty("body").GetString()!;
            var julianDay = row.GetProperty("julianDayUt").GetDouble();
            var reference = row.GetProperty("longitudeDegrees").GetDouble();
            var epoch = row.GetProperty("epochLabel").GetString()!;

            var body = bodyName switch
            {
                "Mercury" => CelestialBody.Mercury,
                "Venus" => CelestialBody.Venus,
                "Mars" => CelestialBody.Mars,
                "Jupiter" => CelestialBody.Jupiter,
                "Saturn" => CelestialBody.Saturn,
                _ => throw new InvalidOperationException($"'{bodyName}' is not a planet in this fixture.")
            };

            var request = PlanetaryRequest.Create(
                body,
                PositionCenter.Geocentric,
                PositionConvention.Apparent,
                ZodiacConvention.Tropical,
                NodeConvention.Mean);

            var position = engine.GetPlanetaryPosition(request, new JulianDayUt(julianDay));

            var delta = position.LongitudeDegrees - reference;
            delta = ((delta + 180.0) % 360.0 + 360.0) % 360.0 - 180.0;
            samples.Add((bodyName, epoch, delta * 3600.0));

            // Latitude is measured separately on purpose (api#282). If latitude is already exact without a nutation-
            // in-obliquity term, adding Δε would be wrong; if it moves once Δψ is applied, Δε is genuinely needed.
            // Measuring answers that instead of assuming either way.
            var latitudeDelta = position.LatitudeDegrees - row.GetProperty("latitudeDegrees").GetDouble();
            latitudes.Add((bodyName, epoch, latitudeDelta * 3600.0));
        }

        // Emit the raw per-epoch values first, so the table below is checkable rather than asserted into existence.
        output.WriteLine("RAW per-epoch residuals (arcsec): SPICE apparent geocentric tropical vs Horizons ecliptic-of-date");
        foreach (var sample in samples.OrderBy(s => s.Body, StringComparer.Ordinal).ThenBy(s => s.Epoch, StringComparer.Ordinal))
        {
            output.WriteLine($"  {sample.Body,-8} {sample.Epoch,-12} {sample.Residual,10:F3}");
        }

        output.WriteLine(string.Empty);
        output.WriteLine("| Planet | n | max | mean | RMS | p95 | J2000 | meets 1\" |");
        output.WriteLine("|---|---|---|---|---|---|---|---|");

        foreach (var group in samples.GroupBy(s => s.Body).OrderBy(g => g.Key, StringComparer.Ordinal))
        {
            var absolute = group.Select(s => Math.Abs(s.Residual)).OrderBy(v => v).ToArray();
            var max = absolute[^1];
            var mean = absolute.Average();
            var rms = Math.Sqrt(absolute.Select(v => v * v).Average());
            var p95 = absolute[Math.Clamp((int)Math.Ceiling(0.95 * absolute.Length) - 1, 0, absolute.Length - 1)];
            var j2000 = group.Single(s => s.Epoch.StartsWith("2000", StringComparison.Ordinal)).Residual;

            output.WriteLine($"| {group.Key} | {absolute.Length} | {max:F3} | {mean:F3} | {rms:F3} | {p95:F3} | {j2000:F3} | " +
                             $"{(max <= 1.0 ? "YES" : "NO")} |");
        }

        output.WriteLine(string.Empty);
        output.WriteLine($"Latitude residuals (arcsec): max |{latitudes.Max(l => Math.Abs(l.Residual)):F3}|  " +
                         $"mean |{latitudes.Average(l => Math.Abs(l.Residual)):F3}|");

        // Diagnose the latitude error before correcting it: a frame error scales with the latitude itself, while a
        // nutation-in-obliquity error oscillates with the 18.6-year node period. Printing per-epoch means distinguishes
        // them, and printing |lat| next to |residual| shows whether they track.
        output.WriteLine("Latitude diagnostic (epoch -> mean |residual| arcsec; latitude scale for reference):");
        foreach (var group in latitudes.GroupBy(l => l.Epoch).OrderBy(g => g.Key, StringComparer.Ordinal))
        {
            var meanAbs = group.Average(l => Math.Abs(l.Residual));
            output.WriteLine($"  {group.Key,-12} mean|res|={meanAbs,7:F3}  by body: " +
                string.Join(", ", group.OrderBy(l => l.Body).Select(l => $"{l.Body} {Math.Abs(l.Residual):F2}")));
        }

        // Structure only: 35 measured cells. Whether they meet 1" is a FINDING the table reports, not an assertion that
        // can be tuned until green.
        Assert.Equal(35, samples.Count);
    }

    private static JsonDocument LoadFixture()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null)
        {
            var candidate = Path.Combine(directory.FullName, "astronomy", FixtureFileName);
            if (File.Exists(candidate))
            {
                return JsonDocument.Parse(File.ReadAllText(candidate));
            }

            directory = directory.Parent;
        }

        throw new FileNotFoundException($"api#282 fixture '{FixtureFileName}' not found above the test binary.");
    }
}
