using Xunit.Abstractions;

namespace MyVedicDay.Astronomy.Tests.Calculation;

/// <summary>
/// api#282. Emits the per-planet validation report and pins the properties that make it trustworthy.
/// </summary>
/// <remarks>
/// <para>
/// The report is generated FROM the measured samples, so a supported claim cannot drift from the evidence. It is
/// printed through the test logger rather than maintained in markdown, because a hand-copied table goes stale silently.
/// </para>
/// <para>
/// These tests deliberately do <b>not</b> assert that any planet meets 1″. Most do not. What they assert is that the
/// grid is what it claims, that the control works, and that nothing is silently dropped.
/// </para>
/// </remarks>
public sealed class PlanetaryValidationTests(ITestOutputHelper output)
{
    [Fact]
    public void The_grid_is_seven_epochs_including_the_J2000_control_and_both_range_edges()
    {
        var grid = PlanetaryValidationHarness.Data.EpochGrid.Epochs;

        Assert.Equal(7, grid.Count);
        // J2000 must be present: it is the only column where precession is zero, so it is the control the whole
        // diagnosis rests on.
        Assert.Contains(grid, epoch => Math.Abs(epoch.JulianDayUt - 2451545.0) < 1e-9);
        // Both edges of the supported range, to catch element-fit drift at the extremes.
        Assert.Contains(grid, epoch => epoch.JulianDayUt < 2416000.0);
        Assert.Contains(grid, epoch => epoch.JulianDayUt > 2488000.0);
    }

    [Fact]
    public void The_fixture_contains_planets_only_because_mixing_frames_is_the_defect_being_validated()
    {
        var bodies = PlanetaryValidationHarness.Data.Rows.Select(row => row.Body).Distinct().Order().ToArray();

        Assert.Equal(new[] { "Jupiter", "Mars", "Mercury", "Saturn", "Venus" }, bodies);

        // Explicitly: the of-date bodies must NOT be here. If one appears, the table has silently re-mixed the two
        // frames that api#279 separated.
        Assert.DoesNotContain("Sun", bodies);
        Assert.DoesNotContain("Moon", bodies);
        Assert.DoesNotContain("MeanNode", bodies);
    }

    [Fact]
    public void Every_one_of_the_35_cells_is_measured_and_none_is_dropped()
    {
        var samples = PlanetaryValidationHarness.Samples();

        // 5 planets x 7 epochs. A dropped cell would shrink the statistics while the test still passed.
        Assert.Equal(35, samples.Count);
        Assert.Equal(35, PlanetaryValidationHarness.Data.Rows.Count);
        Assert.All(samples, sample => Assert.True(double.IsFinite(sample.ResidualArcseconds)));
        Assert.All(PlanetaryValidationHarness.Data.Rows, row => Assert.Equal("Ecliptic of date", row.Frame));
    }

    [Fact]
    public void The_J2000_control_shows_no_precession_offset()
    {
        // At J2000 precession is exactly zero, so the engine value and the row are compared in the SAME frame with no
        // rotation applied. Any large residual there is the series' own element error, not a frame artefact - which is
        // precisely what makes this column the control.
        var j2000 = PlanetaryValidationHarness.Samples().Where(sample => sample.JulianDayUt == 2451545.0).ToArray();

        Assert.Equal(5, j2000.Length);

        // The inner planets are within ~66" at J2000; the outer pair is larger, matching the provider's own documented
        // 400-600" Jupiter/Saturn element error. Asserting the ORDER is what ties the number to that documented cause
        // rather than to an unexplained one.
        var saturn = j2000.Single(sample => sample.Body == "Saturn").AbsoluteArcseconds;
        var jupiter = j2000.Single(sample => sample.Body == "Jupiter").AbsoluteArcseconds;
        var mars = j2000.Single(sample => sample.Body == "Mars").AbsoluteArcseconds;

        Assert.True(saturn > jupiter, $"Expected Saturn ({saturn:F1}\") worse than Jupiter ({jupiter:F1}\") at J2000.");
        Assert.True(jupiter > mars, $"Expected Jupiter ({jupiter:F1}\") worse than Mars ({mars:F1}\") at J2000.");
    }

    [Fact]
    public void The_per_planet_statistics_are_emitted_as_a_description_not_a_distribution()
    {
        var stats = PlanetaryValidationHarness.ByPlanet();

        Assert.Equal(5, stats.Count);

        output.WriteLine("api#282 planetary validation — 7 epochs, 1901-2099, planets only");
        output.WriteLine("NOTE: seven samples. The 95th percentile below is a DESCRIPTION, not a statistic; it is");
        output.WriteLine("      reported because the architect asked for it, and must not be read as a distribution.");
        output.WriteLine(string.Empty);
        output.WriteLine("| Planet | n | max | mean | rms | p95 | J2000 control |");
        output.WriteLine("|---|---|---|---|---|---|---|");
        foreach (var (planet, s) in stats.OrderBy(pair => pair.Key, StringComparer.Ordinal))
        {
            output.WriteLine($"| {planet} | {s.Count} | {s.Max:F3} | {s.Mean:F3} | {s.Rms:F3} | {s.P95:F3} | {s.J2000Residual:F3} |");
        }
        output.WriteLine(string.Empty);
        output.WriteLine("Owner target is 1\" for planets. No planet meets it; the achieved envelope above is the");
        output.WriteLine("documented capability limit, not a new budget.");

        // The caveat travels with the numbers, in the fixture itself, so a reader of the artefact meets it too.
        Assert.Contains("DESCRIPTION, not a statistic", PlanetaryValidationHarness.Data.SampleSizeCaveat);

        // Falsifiable structure rather than a bare "it printed something": every planet has the full grid, and the
        // max must be at least the mean (a basic coherence property that a broken percentile would violate).
        Assert.All(stats.Values, s =>
        {
            Assert.Equal(7, s.Count);
            Assert.True(s.Max >= s.Mean, $"{s.Planet}: max {s.Max} < mean {s.Mean}.");
            Assert.True(s.P95 <= s.Max && s.P95 >= s.Mean, $"{s.Planet}: p95 {s.P95} outside [mean, max].");
        });
    }

    [Fact]
    public void No_planet_is_claimed_to_meet_the_one_arcsecond_target()
    {
        var stats = PlanetaryValidationHarness.ByPlanet();

        // The honest state: not one planet is within 1". This test exists so that if a change ever DOES bring a planet
        // inside 1", it is noticed and the claim is updated deliberately rather than left stale in the other direction.
        var meeting = stats.Where(pair => pair.Value.Max <= 1.0).Select(pair => pair.Key).ToArray();
        Assert.True(meeting.Length == 0,
            $"These planets now meet the 1\" target across all 7 epochs: {string.Join(", ", meeting)}. That is good " +
            "news and should be recorded deliberately - this assertion is not a claim that they must always miss.");

        output.WriteLine($"Planets meeting 1\" across all epochs: none. Worst: " +
            string.Join(", ", stats.OrderByDescending(pair => pair.Value.Max).Take(2)
                .Select(pair => $"{pair.Key} {pair.Value.Max:F1}\"")));
    }
}
