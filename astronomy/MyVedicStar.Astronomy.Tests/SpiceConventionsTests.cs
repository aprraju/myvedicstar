using MyVedicStar.Astronomy.Core;
using MyVedicStar.Astronomy.Reference;
using MyVedicStar.Astronomy.Coordinates;
using MyVedicStar.Astronomy.Jpl.Provider;

namespace MyVedicStar.Astronomy.Tests;

/// <summary>
/// api#282: the convention layer, tested without a native toolkit.
/// </summary>
/// <remarks>
/// These tests hold the implementation to <c>astronomy/SPICE-COMPARISON-CONVENTIONS-282.md</c>. They run everywhere,
/// including where CSPICE is absent, because a convention decision that can only be checked on a machine with the
/// native library is a decision nobody verifies.
/// </remarks>
public sealed class SpiceConventionsTests
{
    [Theory]
    [InlineData(PositionCenter.Geocentric, "EARTH")]
    [InlineData(PositionCenter.Heliocentric, "SUN")]
    public void Observer_is_named_per_conventions(PositionCenter center, string expected) =>
        Assert.Equal(expected, SpiceConventions.ObserverName(center));

    [Fact]
    public void Topocentric_refuses_rather_than_degrading_to_geocentric() =>
        Assert.Throws<AstronomyNotSupportedException>(() => SpiceConventions.ObserverName(PositionCenter.Topocentric));

    [Theory]
    [InlineData(PositionConvention.Geometric, "NONE")]
    [InlineData(PositionConvention.Apparent, "LT+S")]
    public void Aberration_matches_the_conventions_document(PositionConvention convention, string expected) =>
        Assert.Equal(expected, SpiceConventions.AberrationCorrection(convention));

    /// <summary>
    /// The frame string is fixed at J2000. This is the api#279 guard: if someone changes it to ECLIPJ2000 to "make the
    /// comparison easier", the frame stage stops being attributable and the 1300" incident becomes reproducible.
    /// </summary>
    [Fact]
    public void Frame_is_J2000_never_ecliptic() => Assert.Equal("J2000", SpiceConventions.Frame);

    /// <summary>
    /// The precession duplicate must equal the Coordinates implementation. Two copies of a formula is a defect
    /// waiting to happen; this test is what stops the copies drifting.
    /// </summary>
    [Theory]
    [InlineData(2451545.0)]
    [InlineData(2415385.5)]
    [InlineData(2488069.5)]
    [InlineData(2378496.5)]
    public void Precession_duplicate_agrees_with_Coordinates(double jdTt) =>
        Assert.Equal(
            EclipticOfDate.PrecessionArcseconds(jdTt),
            SpiceConventions.PrecessionArcseconds(jdTt),
            precision: 12);

    /// <summary>J2000 is the zero-precession control; the residual at that epoch cannot be precession.</summary>
    [Fact]
    public void Precession_is_exactly_zero_at_J2000() =>
        Assert.Equal(0.0, SpiceConventions.PrecessionArcseconds(2451545.0), precision: 12);

    /// <summary>
    /// The TDB periodic term must agree with Coordinates. A mismatch here is a time-scale error that would appear as a
    /// body-dependent residual and be misread as numerics.
    /// </summary>
    [Theory]
    [InlineData(2451545.0)]
    [InlineData(2451545.0 + 365.25)]
    [InlineData(2451545.0 + 3652.5)]
    public void Tdb_periodic_term_agrees_with_Coordinates(double jdTt) =>
        Assert.Equal(
            TimeScales.TdbMinusTtSeconds(jdTt),
            SpiceConventions.TdbMinusTtSeconds(jdTt),
            precision: 12);

    /// <summary>
    /// Ephemeris seconds are seconds since J2000 TDB, so J2000 itself must be ~0, not 2451545 x 86400.
    /// A units mix-up here is a 5e9-second error, which is thousands of years.
    /// </summary>
    [Fact]
    public void Ephemeris_seconds_at_J2000_is_near_zero()
    {
        using var seam = TtConversionSeam.Installed(dt => dt, dt => dt);
        var et = SpiceConventions.EphemerisSeconds(new UtInstant(2451545.0), seam);
        Assert.InRange(et, -1.0, 1.0);
    }

    /// <summary>A day later must be ~86400 s. This catches a scale error the J2000 case alone would miss.</summary>
    [Fact]
    public void Ephemeris_seconds_advance_by_86400_per_day()
    {
        using var seam = TtConversionSeam.Installed(dt => dt, dt => dt);
        var et0 = SpiceConventions.EphemerisSeconds(new UtInstant(2451545.0), seam);
        var et1 = SpiceConventions.EphemerisSeconds(new UtInstant(2451546.0), seam);
        Assert.InRange(et1 - et0, 86399.0, 86401.0);
    }

    /// <summary>The seam is required; absence must refuse, not silently assume delta-T is zero.</summary>
    [Fact]
    public void Ephemeris_seconds_requires_a_seam() =>
        Assert.Throws<ArgumentNullException>(() =>
            SpiceConventions.EphemerisSeconds(new UtInstant(2451545.0), null!));

    /// <summary>Empty is a seam state, and converting through it must throw rather than invent a conversion.</summary>
    [Fact]
    public void Uninstalled_seam_refuses_the_time_chain()
    {
        using var seam = TtConversionSeam.Uninstalled();
        Assert.Throws<InvalidOperationException>(() =>
            SpiceConventions.EphemerisSeconds(new UtInstant(2451545.0), seam));
    }

    /// <summary>
    /// The J2000 equatorial-to-ecliptic rotation must move the vernal equinox onto the ecliptic (latitude 0) and leave
    /// longitude where it started, since the rotation is about the x axis.
    /// </summary>
    [Fact]
    public void J2000_to_ecliptic_keeps_x_axis_longitude_and_flattens_latitude()
    {
        var (lon, lat) = SpiceConventions.ToJ2000Ecliptic(1.0, 0.0, 0.0);
        Assert.Equal(0.0, lon, precision: 9);
        Assert.Equal(0.0, lat, precision: 9);
    }

    /// <summary>
    /// The equatorial north pole lies (90 - obliquity) above the ecliptic, not at the obliquity itself. This pins the
    /// rotation direction: getting the sign of the rotation wrong turns +66.56 into -66.56, which is a 133 degree error
    /// in latitude that a loose tolerance would hide.
    /// </summary>
    [Fact]
    public void J2000_to_ecliptic_places_equatorial_north_at_ninety_minus_obliquity()
    {
        var (_, lat) = SpiceConventions.ToJ2000Ecliptic(0.0, 0.0, 1.0);
        Assert.Equal(90.0 - SpiceConventions.J2000MeanObliquityDegrees, lat, precision: 9);
    }

    /// <summary>
    /// api#282. The target mapping is a convention, and it is not uniform: the outer planets are asked for as system
    /// barycentres because DE440 does not carry their body centres. This test pins the exact string per body so an
    /// edit cannot quietly swap a barycentre for a centre or back - which would either restore the
    /// <c>SPICE(SPKINSUFFDATA)</c> failure (centres are absent) or silently change the basis of a published residual
    /// (barycentre published as a centre). A convention recorded only in prose is the failure mode this test exists
    /// to prevent.
    /// </summary>
    [Theory]
    [InlineData(CelestialBody.Sun, "SUN")]
    [InlineData(CelestialBody.Moon, "MOON")]
    [InlineData(CelestialBody.Mercury, "MERCURY")]
    [InlineData(CelestialBody.Venus, "VENUS")]
    [InlineData(CelestialBody.Mars, "MARS BARYCENTER")]
    [InlineData(CelestialBody.Jupiter, "JUPITER BARYCENTER")]
    [InlineData(CelestialBody.Saturn, "SATURN BARYCENTER")]
    public void Each_body_requests_the_naif_target_the_shipped_kernel_can_actually_serve(
        CelestialBody body, string expected)
    {
        Assert.Equal(expected, SpiceConventions.TargetName(body));
    }

    /// <summary>
    /// The barycentre basis must be derivable from the mapping, not only from its documentation, so provenance can
    /// record which basis a number is on. Mars/Jupiter/Saturn answer with a system barycentre; Mercury/Venus with
    /// their own centre (their barycentre coincides with it).
    /// </summary>
    [Fact]
    public void The_barycentre_basis_is_derivable_for_every_mapped_body()
    {
        CelestialBody[] barycentric =
            [CelestialBody.Mars, CelestialBody.Jupiter, CelestialBody.Saturn];
        CelestialBody[] centred =
            [CelestialBody.Sun, CelestialBody.Moon, CelestialBody.Mercury, CelestialBody.Venus];

        foreach (var body in barycentric)
        {
            Assert.True(SpiceConventions.UsesSystemBarycentre(body), $"{body} must report a barycentre basis.");
            Assert.EndsWith("BARYCENTER", SpiceConventions.TargetName(body), StringComparison.Ordinal);
        }

        foreach (var body in centred)
        {
            Assert.False(SpiceConventions.UsesSystemBarycentre(body), $"{body} must report a body-centre basis.");
            Assert.DoesNotContain("BARYCENTER", SpiceConventions.TargetName(body), StringComparison.Ordinal);
        }
    }
}
