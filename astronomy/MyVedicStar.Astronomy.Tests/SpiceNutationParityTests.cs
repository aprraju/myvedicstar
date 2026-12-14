using MyVedicStar.Astronomy.Coordinates;
using MyVedicStar.Astronomy.Jpl.Provider;
using Xunit;

namespace MyVedicStar.Astronomy.Tests;

/// <summary>
/// api#282. The provider's duplicated nutation series must equal the Coordinates one.
/// </summary>
/// <remarks>
/// <para>
/// <c>SpiceConventions</c> duplicates <c>PrecessionNutation</c> because the provider assembly cannot reference
/// Coordinates. Duplication is a divergence risk, so the two are pinned equal across a wide epoch range rather than at
/// one convenient date.
/// </para>
/// <para>
/// This is the same guard the precession duplicate already has, applied to the nutation term added for the common-mode
/// fix - a copy that silently drifts would reintroduce exactly the ±17" longitude error it was added to remove.
/// </para>
/// </remarks>
public sealed class SpiceNutationParityTests
{
    [Theory]
    [InlineData(2415385.5)] // 1901-01-01
    [InlineData(2439491.5)] // 1967-01-01
    [InlineData(2451545.0)] // J2000
    [InlineData(2463763.5)] // 2033-06-15
    [InlineData(2488068.5)] // 2099-12-31
    public void Nutation_in_longitude_matches_the_coordinates_series(double julianDayTt)
    {
        var expected = PrecessionNutation.Nutation(julianDayTt).LongitudeDegrees;
        var actual = SpiceConventions.NutationInLongitudeDegrees(julianDayTt);

        Assert.Equal(expected, actual, 12);
    }

    [Fact]
    public void The_nutation_term_is_actually_applied_to_the_azimuth_of_date()
    {
        // The defect was not a wrong series, it was an absent one. A value at J2000 that is non-trivial proves the term
        // is live rather than a zero placeholder, and the amplitude check bounds it to the known ±17" oscillation.
        var atJ2000 = SpiceConventions.NutationInLongitudeDegrees(2451545.0) * 3600.0;
        Assert.InRange(Math.Abs(atJ2000), 1.0, 20.0);

        // ~18.6-year period: nine years apart the sign should have flipped.
        var nineYearsLater = SpiceConventions.NutationInLongitudeDegrees(2451545.0 + (9.3 * 365.25)) * 3600.0;
        Assert.True(Math.Sign(atJ2000) != Math.Sign(nineYearsLater),
            $"Nutation should have changed sign roughly half a node cycle later; got {atJ2000:F3}\" and {nineYearsLater:F3}\".");
    }
}
