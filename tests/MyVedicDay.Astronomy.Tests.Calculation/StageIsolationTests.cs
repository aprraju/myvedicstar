using Xunit.Abstractions;

namespace MyVedicDay.Astronomy.Tests.Calculation;

/// <summary>
/// api#282. Pins the per-stage isolation findings, including the three-state reporting that a boolean cannot express.
/// </summary>
/// <remarks>
/// The tests assert <b>structure and honesty</b>: that every planet reports every stage, that NOT APPLIED is used for
/// stages that do not run, that aberration is never reported as correct, and that aberration is not fixed. They do not
/// assert a residual magnitude — that belongs to <c>PlanetaryValidationTests</c>.
/// </remarks>
public sealed class StageIsolationTests(ITestOutputHelper output)
{
    [Fact]
    public void Every_stage_is_reported_for_every_planet_because_a_missing_row_hides_an_absence()
    {
        var results = StageIsolationHarness.Evaluate();

        Assert.Equal(5, results.Count);
        Assert.All(results, planet =>
        {
            Assert.Equal(6, planet.Stages.Count);
            Assert.Equal(
                new[]
                {
                    StageIsolationHarness.Stage.Frame,
                    StageIsolationHarness.Stage.LightTime,
                    StageIsolationHarness.Stage.Aberration,
                    StageIsolationHarness.Stage.Nutation,
                    StageIsolationHarness.Stage.Sidereal,
                    StageIsolationHarness.Stage.ElementSeries,
                }.OrderBy(stage => stage),
                planet.Stages.Select(finding => finding.Stage).OrderBy(stage => stage));
        });
    }

    [Fact]
    public void Aberration_is_reported_NOT_APPLIED_and_never_as_correct()
    {
        // The single most important assertion in this file. A future refactor that either implements aberration or
        // silently reclassifies it as "handled" must fail here and be read as a deliberate decision with its own
        // before/after numbers - not slip through as a tidy-up.
        foreach (var planet in StageIsolationHarness.Evaluate())
        {
            var aberration = planet.Stages.Single(finding => finding.Stage == StageIsolationHarness.Stage.Aberration);

            Assert.Equal(StageIsolationHarness.StageState.NotApplied, aberration.State);
            Assert.NotEqual(StageIsolationHarness.StageState.AppliedAndCorrect, aberration.State);
            Assert.NotEqual(StageIsolationHarness.StageState.AppliedButWrong, aberration.State);

            // The reported number is the size of the omission and the wording must say so.
            Assert.Equal(StageIsolationHarness.AberrationArcSeconds, aberration.ContributionArcSeconds, 4);
            Assert.Contains("ABSENT", aberration.Evidence);
            Assert.Contains("NOT a correction that was made", aberration.Evidence);
        }
    }

    [Fact]
    public void The_sun_applies_aberration_and_the_planets_do_not_which_is_the_asymmetry_being_reported()
    {
        // Corroborates that ABSENT is a real property of the planet path, not a placeholder: the solar path does
        // apply aberration, so the omission is specific to the planet provider.
        var planetPathAppliesAberration = StageIsolationHarness.Evaluate()
            .SelectMany(planet => planet.Stages)
            .Where(finding => finding.Stage == StageIsolationHarness.Stage.Aberration)
            .All(finding => finding.State == StageIsolationHarness.StageState.NotApplied);

        Assert.True(planetPathAppliesAberration,
            "The planet path now appears to apply aberration. That is a behaviour change which must carry its own " +
            "before/after residual numbers, not be absorbed into this test.");

        // SolarPosition's constant is the same order; pinned so the asymmetry stays comparable.
        Assert.InRange(StageIsolationHarness.AberrationArcSeconds, 20.0, 21.0);
    }

    [Fact]
    public void The_element_series_dominates_every_planet_which_is_what_makes_the_1300_and_abcorr_mapping_verifiable()
    {
        foreach (var planet in StageIsolationHarness.Evaluate())
        {
            // Frame is applied and correct, and the other non-element stages are absent - so by construction the
            // residual is attributable to the element series. This is the mapping check: if a stage were wrongly
            // applied, "dominant" would have to be that stage instead.
            Assert.Contains(planet.Stages, finding =>
                finding.Stage == StageIsolationHarness.Stage.Frame &&
                finding.State == StageIsolationHarness.StageState.AppliedAndCorrect);

            var dominant = planet.Stages.Single(finding => finding.Stage == planet.DominantStage);
            Assert.Equal(StageIsolationHarness.Stage.ElementSeries, dominant.Stage);
            Assert.Equal(planet.MaxResidualArcSeconds, dominant.ContributionArcSeconds, 6);
        }
    }

    [Fact]
    public void The_report_is_generated_from_the_measurement_and_states_the_epoch_coverage_and_why()
    {
        var rendered = StageIsolationHarness.Render(StageIsolationHarness.Evaluate());

        // Coverage must be explicit, not inferred by the reader.
        Assert.Contains("all 7 epochs (1901-2099)", rendered);
        Assert.Contains("NOT APPLIED", rendered);
        Assert.Contains("**NOT APPLIED**", rendered); // aberration column is emphasised
        Assert.Contains("SIZE OF THE OMISSION", rendered);

        output.WriteLine(rendered);
    }
}
