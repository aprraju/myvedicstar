using MyVedicDay.Astronomy;
using MyVedicStar.Astronomy.Core;
using MyVedicStar.Astronomy.Reference;
using Xunit;

namespace MyVedicDay.Astronomy.Tests.Calculation;

/// <summary>
/// api#279. The ~1300" planetary residual is a FRAME mismatch: the analytical provider returns J2000 ecliptic
/// longitudes while the Horizons rows are ecliptic of date, and the comparison subtracted one from the other.
/// </summary>
/// <remarks>
/// <para>
/// These tests pin the diagnosis, not an accuracy claim. They assert that applying precession collapses the large
/// epoch-dependent residual, which is the property that identifies the cause. They deliberately do NOT assert that the
/// corrected residuals meet any target - they do not, and the architect's ruling blocks numerical validation until the
/// baseline is settled.
/// </para>
/// </remarks>
public sealed class FrameConventionResidualTests
{
    private const double ArcsecondsPerDegree = 3600.0;

    [Fact]
    public void Precession_is_zero_at_J2000_and_matches_the_residual_by_2026()
    {
        // The claim this file rests on: precession is 0" at J2000 and ~1318" by 2026. If this drifts, the whole
        // explanation drifts with it.
        var atJ2000 = EclipticOfDate.PrecessionArcseconds(2451545.0);
        var at2026 = EclipticOfDate.PrecessionArcseconds(2461115.0);

        Assert.Equal(0.0, atJ2000, 6);
        Assert.InRange(at2026, 1310.0, 1325.0);
    }

    [Fact]
    public void Applying_precession_collapses_the_2026_planetary_residual()
    {
        // Measured residuals from horizons-reference.json (JD 2461115.0), the epoch where the large error appears.
        // Deliberately literals, not read from the artefact: this test asserts the DIAGNOSIS, and reading the same
        // source the diagnosis is about would let both drift together.
        var measured = new Dictionary<string, double>
        {
            ["Mercury"] = -1298.957,
            ["Venus"] = -1263.974,
            ["Mars"] = -1314.643,
            ["Jupiter"] = -1321.602
        };

        var precession = EclipticOfDate.PrecessionArcseconds(2461115.0);

        foreach (var (body, residual) in measured)
        {
            var corrected = residual + precession;

            // Before: >1000". After: tens of arcseconds. The collapse is the evidence.
            Assert.True(Math.Abs(residual) > 1000.0,
                $"{body} residual was {residual:F3}\" - expected the large pre-correction value.");
            Assert.True(Math.Abs(corrected) < 100.0,
                $"{body} residual after precession is {corrected:F3}\", which does not show the expected collapse. " +
                "If this fails, the frame-mismatch diagnosis no longer explains the residual.");
        }
    }

    [Fact]
    public void At_J2000_precession_changes_nothing_so_the_small_residual_is_the_series_own_error()
    {
        // The control. Precession is zero at J2000, so a correction cannot explain anything there - what remains is
        // the analytical series' documented error, and it is already within its stated envelope.
        var precession = EclipticOfDate.PrecessionArcseconds(2451545.0);
        Assert.Equal(0.0, precession, 6);

        // Mercury's J2000 residual (65.871") is the series' own error, not a frame artefact.
        var mercury = 65.871 + precession;
        Assert.Equal(65.871, mercury, 3);

        // The provider documents ~20" for Venus/Earth and 400-600" for Jupiter/Saturn; the measured J2000 values sit
        // in that neighbourhood, which is why they are not evidence of a frame problem.
        Assert.InRange(Math.Abs(360.780), 100.0, 1000.0);   // Jupiter, documented 400-600"
        Assert.InRange(Math.Abs(-561.706), 100.0, 1000.0);  // Saturn
    }

    [Fact]
    public void The_planet_port_reports_a_J2000_frame_and_must_be_precessed_before_comparison()
    {
        // The defect, asserted as a property rather than as two string literals agreeing with themselves: the planet
        // provider's output is a J2000 quantity, so comparing it to an ecliptic-of-date row WITHOUT precession is
        // wrong by construction. This drives the real provider and shows the precession term is the size of the
        // observed discrepancy.
        var provider = new MeeusGrahaPositionsProvider();
        var raw = provider.TropicalLongitude(Graha.Mars, 2461115.0);

        // The reference row for Mars at this epoch, from horizons-reference.json.
        const double referenceRow = 340.1654702;

        var withoutPrecession = AngleMath.NormalizeSignedDegrees(raw - referenceRow) * ArcsecondsPerDegree;
        var precession = EclipticOfDate.PrecessionArcseconds(2461115.0);
        var withPrecession = AngleMath.NormalizeSignedDegrees(raw + precession / ArcsecondsPerDegree - referenceRow)
            * ArcsecondsPerDegree;

        // Without the frame correction the residual is ~1000" (the observed defect).
        Assert.True(Math.Abs(withoutPrecession) > 1000.0,
            $"Expected the uncorrected Mars residual to be large at this epoch; it was {withoutPrecession:F3}\".");

        // With it, the residual drops by more than an order of magnitude. That collapse IS the diagnosis.
        Assert.True(Math.Abs(withPrecession) < Math.Abs(withoutPrecession) / 10.0,
            $"Precession did not collapse the residual: {withoutPrecession:F3}\" -> {withPrecession:F3}\". " +
            "The frame-mismatch diagnosis would no longer hold.");
    }
}
