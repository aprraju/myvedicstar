namespace MyVedicDay.Astronomy.Tests.Calculation;

/// <summary>
/// api#282. Pins the evidence behind the Saturn classification, so the finding cannot silently drift.
/// </summary>
/// <remarks>
/// <para>
/// The architect's ruling required deciding between (A) an implementation defect and (B) the documented figure not
/// being a per-epoch bound. The verdict is (B); see <c>astronomy/SATURN-ELEMENT-CLASSIFICATION-282.md</c>.
/// </para>
/// <para>
/// These tests pin the <b>premises</b> of that verdict, not the residual magnitudes. If someone changes the element
/// table, moves the fit-interval comment, or drops the out-of-interval epochs, the reasoning behind the verdict stops
/// holding and these tests say so.
/// </para>
/// </remarks>
public sealed class SaturnElementClassificationTests
{
    /// <summary>JPL documents the elements as valid 1800-2050 AD; beyond that they are explicitly not valid.</summary>
    private const double FitIntervalStartJd = 2378496.5; // 1800-01-01
    private const double FitIntervalEndJd = 2469807.5;   // 2050-01-01

    [Fact]
    public void Two_of_the_validation_epochs_deliberately_sit_outside_the_documented_element_fit_interval()
    {
        var outside = PlanetaryValidationHarness.Data.EpochGrid.Epochs
            .Where(epoch => epoch.JulianDayUt < FitIntervalStartJd || epoch.JulianDayUt > FitIntervalEndJd)
            .Select(epoch => epoch.Label)
            .ToArray();

        // This is the fact that makes the Saturn result interpretable. JPL: the elements are "not valid outside the
        // given time-interval over which they were fit."
        Assert.Equal(new[] { "2066-01-01", "2099-12-31" }, outside);
    }

    [Fact]
    public void Saturns_largest_residuals_occur_at_the_out_of_interval_epochs_and_not_inside_it()
    {
        var saturn = PlanetaryValidationHarness.Samples()
            .Where(sample => sample.Body == "Saturn")
            .ToArray();

        var inside = saturn.Where(sample => sample.JulianDayUt <= FitIntervalEndJd).ToArray();
        var outside = saturn.Where(sample => sample.JulianDayUt > FitIntervalEndJd).ToArray();

        var worst = saturn.OrderByDescending(sample => sample.AbsoluteArcseconds).First();
        var worstInside = inside.OrderByDescending(sample => sample.AbsoluteArcseconds).First();

        // The single worst Saturn epoch is beyond the fit interval. That is where the -1292" lives.
        Assert.True(worst.AbsoluteArcseconds > worstInside.AbsoluteArcseconds,
            $"Saturn's worst epoch ({worst.EpochLabel}, {worst.AbsoluteArcseconds:F1}\") is not outside the fit interval - " +
            "the classification reasoning assumes it is.");
        Assert.Contains(outside, sample => ReferenceEquals(sample, worst) || sample.EpochLabel == worst.EpochLabel);

        // Inside the interval Saturn stays within roughly the documented 600" nominal. This is the observation that
        // makes reading the figure as a typical value - rather than a ceiling - coherent.
        Assert.All(inside, sample => Assert.True(sample.AbsoluteArcseconds < 700.0,
            $"Saturn {sample.EpochLabel} = {sample.AbsoluteArcseconds:F1}\" inside the 1800-2050 fit interval; the " +
            "verdict assumed the in-interval spread stays near the documented 600\" nominal."));
    }

    [Fact]
    public void The_fit_interval_is_still_the_one_jpl_documents()
    {
        // Guard against a silent widening of the claimed validity range. JPL Table 1 is fitted to 1800-2050; there is
        // no table for 1900-2100, and the repo's supported range exceeds the fit on both ends.
        Assert.True(FitIntervalEndJd < 2488068.5, "The late validation epoch must lie beyond the documented fit end.");

        // 1800 < 1901 and 2050 < 2099: the product supports a wider span than the elements were fitted for.
        Assert.True(FitIntervalStartJd < 2415385.5);
        Assert.True(FitIntervalEndJd < 2488068.5);
    }
}
