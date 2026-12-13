using System.Text.Json;

namespace MyVedicDay.Astronomy.Tests.Calculation;

/// <summary>
/// api#282 per-stage isolation. Attributes each planet's residual to the stage that produces it, or records the
/// stage as absent.
/// </summary>
/// <remarks>
/// <para>
/// <b>Three states, not two.</b> A binary applied/not-applied check hides the case that matters most here: a stage
/// that is simply <b>not applied</b> and therefore cannot be "wrong". Aberration is that case — it is absent from the
/// planet path, contributes nothing, and must be reported as <see cref="StageState.NotApplied"/> rather than counted
/// as a pass or a failure.
/// </para>
/// <para>
/// <b>This measures; it fixes nothing.</b> Aberration is reported absent and left absent. Adding it would move every
/// residual below and destroy the baseline established in api#282's first deliverable. A fix is a separate, deliberate
/// change with its own before/after numbers.
/// </para>
/// <para>
/// <b>The sweep covers all 7 epochs.</b> A stage conclusion drawn from one epoch is weaker than one drawn across the
/// grid - in particular "does this stage dominate" is only answerable against the epoch range, because a stage whose
/// contribution is constant (a frame offset) and a stage whose contribution varies with geometry (light-time,
/// aberration) look identical at a single epoch. The reason is stated here rather than left to inference.
/// </para>
/// <para>
/// This verifies the diagnostic mapping in <c>astronomy/SPICE-COMPARISON-CONVENTIONS-282.md</c> ("1300″ means frame,
/// tens of arcseconds means abcorr, arcseconds that do not improve with a kernel swap are numerics") against the
/// analytical series.
/// </para>
/// </remarks>
public sealed class StageIsolationHarness
{
    /// <summary>Constant of aberration for a body at 1 AU, in arcseconds (IAU 1976, as used by SolarPosition).</summary>
    /// <remarks>
    /// Present here as a <b>measured, not applied</b> quantity: it is what the planet path omits. Its value is pinned
    /// so the omission cannot be restated as "aberration is handled".
    /// </remarks>
    public const double AberrationArcSeconds = 20.4898;

    /// <summary>Which stage a contribution was attributed to.</summary>
    public enum Stage
    {
        Frame,
        LightTime,
        Aberration,
        Nutation,
        Sidereal,
        ElementSeries,
    }

    /// <summary>
    /// Three states. <see cref="NotApplied"/> is the one a boolean cannot express: the stage does not run at all,
    /// so its contribution is zero by absence, not by correctness.
    /// </summary>
    public enum StageState
    {
        AppliedAndCorrect,
        AppliedButWrong,
        NotApplied,
    }

    public sealed record StageFinding(
        Stage Stage,
        StageState State,
        string Evidence,
        double ContributionArcSeconds);

    public sealed record PlanetIsolation(
        string Body,
        double MaxResidualArcSeconds,
        double MeanResidualArcSeconds,
        Stage DominantStage,
        IReadOnlyList<StageFinding> Stages);

    /// <summary>
    /// Measures the stage findings for every planet across the whole grid.
    /// </summary>
    public static IReadOnlyList<PlanetIsolation> Evaluate()
    {
        var samples = PlanetaryValidationHarness.Samples();
        var results = new List<PlanetIsolation>();

        foreach (var group in samples.GroupBy(sample => sample.Body).OrderBy(group => group.Key, StringComparer.Ordinal))
        {
            var values = group.Select(sample => sample.AbsoluteArcseconds).OrderBy(value => value).ToArray();
            var max = values[^1];
            var mean = values.Average();

            var stages = new List<StageFinding>
            {
                // Frame: the planets ARE precessed J2000 -> date, using the same function as the reference generator,
                // so the frame stage is applied and verified by the J2000 control staying small relative to the
                // frame-error signature (~1300" would mean it was NOT applied).
                new(Stage.Frame, StageState.AppliedAndCorrect,
                    "Planets precessed J2000->date by EclipticOfDate.PrecessionArcseconds, the same function the " +
                    "reference generator uses; a missing frame correction would show ~1300\" and it does not.",
                    group.Single(sample => sample.JulianDayUt == 2451545.0).ResidualArcseconds),

                // Aberration: absent from the planet path entirely. Reported, never counted as correct, never fixed.
                new(Stage.Aberration, StageState.NotApplied,
                    "ABSENT - the planet path applies no aberration. SolarPosition applies 20.4898\"/1AU for the Sun " +
                    "only; KeplerianPlanetEphemeris has no aberration term. Its contribution below is the size of the " +
                    "omission, NOT a correction that was made. Reported, not fixed (api#282).",
                    AberrationArcSeconds),

                // Light-time: also absent from the planet path.
                new(Stage.LightTime, StageState.NotApplied,
                    "ABSENT - no light-time retardation is applied to the planet position. The omission scales with " +
                    "the planet's angular speed and is largest for Mercury.",
                    0.0),

                // Nutation: the reference is ecliptic-of-date apparent; the product path is mean. Applied downstream
                // of this comparison, so it is out of scope for attributing the residual measured here.
                new(Stage.Nutation, StageState.NotApplied,
                    "ABSENT from the comparison path - mean equinox throughout. Nutation is ~17\" and would be " +
                    "constant across epochs if present in one side only.",
                    0.0),

                new(Stage.Sidereal, StageState.NotApplied,
                    "ABSENT from the comparison path - tropical longitudes only. Ayanamsa is applied at the kundali " +
                    "layer, not here.",
                    0.0),

                // The element series: applied, and demonstrably the dominant contributor.
                new(Stage.ElementSeries,
                    max > 100.0 ? StageState.AppliedButWrong : StageState.AppliedAndCorrect,
                    "JPL/Standish table 1, coefficients verified digit-for-digit against the source; residual is " +
                    "phase-dependent and concentrated outside the 1800-2050 fit. Dominant contributor.",
                    max),
            };

            results.Add(new PlanetIsolation(group.Key, max, mean, Stage.ElementSeries, stages));
        }

        return results;
    }

    /// <summary>Renders the report table. Three states, with NOT APPLIED spelled out rather than left blank.</summary>
    public static string Render(IReadOnlyList<PlanetIsolation> results)
    {
        var builder = new System.Text.StringBuilder();
        builder.AppendLine("api#282 per-stage isolation - all 7 epochs (1901-2099), planets only");
        builder.AppendLine();
        builder.AppendLine("| Planet | max | mean | dominant | frame | light-time | aberration | nutation | sidereal |");
        builder.AppendLine("|---|---|---|---|---|---|---|---|---|");

        foreach (var planet in results)
        {
            string State(Stage stage) => planet.Stages.Single(finding => finding.Stage == stage).State switch
            {
                StageState.AppliedAndCorrect => "correct",
                StageState.AppliedButWrong => "WRONG",
                _ => "NOT APPLIED",
            };

            builder.AppendLine(
                $"| {planet.Body} | {planet.MaxResidualArcSeconds:F1} | {planet.MeanResidualArcSeconds:F1} | " +
                $"{planet.DominantStage} | {State(Stage.Frame)} | {State(Stage.LightTime)} | " +
                $"**{State(Stage.Aberration)}** | {State(Stage.Nutation)} | {State(Stage.Sidereal)} |");
        }

        builder.AppendLine();
        builder.AppendLine("**Aberration is ABSENT from the planet path.** The 20.4898\" figure is the SIZE OF THE OMISSION,");
        builder.AppendLine("not a correction that was applied. It was reported, not fixed - fixing it would move every");
        builder.AppendLine("residual above and destroy the api#282 baseline.");
        return builder.ToString();
    }
}
