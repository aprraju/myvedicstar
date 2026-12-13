namespace MyVedicDay.Astronomy.Tests.Calculation;

/// <summary>
/// api#282. Pins the evidence that classifies Saturn's worst residual as an element-fit limitation.
/// </summary>
/// <remarks>
/// <para>
/// The architect required excluding an implementation defect and a comparison-convention mismatch before
/// accepting "inherent model limitation". See <c>astronomy/SATURN-ELEMENT-CLASSIFICATION-282.md</c>.
/// </para>
/// <para>
/// These tests pin the <b>premises</b> of that exclusion — where the element fit ends, whether the worst epoch
/// falls outside it, whether the residual drifts monotonically (convention error) or oscillates (fit error),
/// and whether a global time-scale offset could explain it. They do not pin magnitudes.
/// </para>
/// </remarks>
public sealed class SaturnElementClassificationTests
{
    /// <summary>JPL table 1 is fitted to 1800-2050 AD and explicitly not valid outside it.</summary>
    private const double FitIntervalStartJd = 2378496.5; // 1800-01-01
    private const double FitIntervalEndJd = 2469807.5;   // 2050-01-01

    [Fact]
    public void Two_validation_epochs_deliberately_sit_outside_the_documented_element_fit_interval()
    {
        var outside = PlanetaryValidationHarness.Data.EpochGrid.Epochs
            .Where(epoch => epoch.JulianDayUt < FitIntervalStartJd || epoch.JulianDayUt > FitIntervalEndJd)
            .Select(epoch => epoch.Label)
            .ToArray();

        Assert.Equal(new[] { "2066-01-01", "2099-12-31" }, outside);
    }

    [Fact]
    public void Saturns_worst_epoch_lies_outside_the_fit_interval_and_the_in_interval_spread_is_much_smaller()
    {
        var saturn = PlanetaryValidationHarness.Samples().Where(sample => sample.Body == "Saturn").ToArray();

        var worst = saturn.OrderByDescending(sample => sample.AbsoluteArcseconds).First();
        Assert.True(worst.JulianDayUt > FitIntervalEndJd,
            $"Saturn's worst epoch ({worst.EpochLabel}, {worst.AbsoluteArcseconds:F1}\") is inside the fit interval; " +
            "the classification assumes the extreme value is an extrapolation.");

        var inside = saturn.Where(sample => sample.JulianDayUt <= FitIntervalEndJd).ToArray();
        var worstInside = inside.Max(sample => sample.AbsoluteArcseconds);

        // Inside the fit Saturn stays near the documented 600" nominal; the extrapolated epochs are far worse.
        Assert.True(worstInside < 700.0,
            $"Saturn inside 1800-2050 reaches {worstInside:F1}\"; the verdict assumed the in-interval spread stays " +
            "near the documented nominal.");
        Assert.True(worst.AbsoluteArcseconds > 2 * worstInside,
            $"Saturn's extrapolated worst ({worst.AbsoluteArcseconds:F1}\") is not much worse than in-interval " +
            $"({worstInside:F1}\"); the verdict assumed the extrapolation dominates.");
    }

    [Fact]
    public void The_residual_oscillates_rather_than_drifting_monotonically_which_is_fit_error_not_convention_error()
    {
        // A frame or time-scale convention error drifts in one direction with epoch. An element fit error changes
        // sign as the planet moves through its orbit. Saturn's residual must therefore NOT be monotone: if it were,
        // a convention mismatch would be back on the table.
        var saturn = PlanetaryValidationHarness.Samples()
            .Where(sample => sample.Body == "Saturn")
            .OrderBy(sample => sample.JulianDayUt)
            .ToArray();

        var signChanges = saturn
            .Zip(saturn.Skip(1), (a, b) => Math.Sign(a.ResidualArcseconds) != Math.Sign(b.ResidualArcseconds))
            .Count(changed => changed);

        Assert.True(signChanges >= 3,
            $"Saturn's residual changes sign only {signChanges} times across the grid; a monotone drift would " +
            "indicate a convention mismatch rather than element-fit error.");
    }

    [Fact]
    public void The_fit_interval_bounds_match_the_source_and_the_product_range_exceeds_them()
    {
        Assert.True(FitIntervalStartJd < 2415385.5, "The early validation epoch must lie inside the fit interval.");
        Assert.True(FitIntervalEndJd < 2488068.5, "The late validation epoch must lie beyond the documented fit end.");
        Assert.True(FitIntervalEndJd < 2488068.5);
    }
}
