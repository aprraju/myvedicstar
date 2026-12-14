using MyVedicStar.Astronomy.Core;
using MyVedicStar.Astronomy.Jpl.Provider;
using Xunit;

namespace MyVedicStar.Astronomy.Tests;

/// <summary>
/// api#282. Pins the NAIF target mapping per body.
/// </summary>
/// <remarks>
/// <para>
/// The mapping was previously inconsistent: Jupiter and Saturn were requested at their barycentres while Mars asked
/// for a body centre that DE440 does not carry, so three planets answered and one threw. That split existed only in the
/// code and could be changed by a one-word edit with nothing to catch it.
/// </para>
/// <para>
/// A convention recorded only in prose is what this track keeps producing; these assertions make the mapping itself
/// the artifact under test.
/// </para>
/// </remarks>
public sealed class SpiceTargetMappingTests
{
    /// <summary>
    /// The mapping, written out once. Changing a value here and in the provider independently is the failure this
    /// test exists to catch, so the expectation is stated explicitly rather than derived from the provider.
    /// </summary>
    public static TheoryData<CelestialBody, string, bool> ExpectedMapping => new()
    {
        // Sun and Moon are single bodies with no moon system: body centre, not barycentre.
        { CelestialBody.Sun, "SUN", false },
        { CelestialBody.Moon, "MOON", false },

        // Uniform: every planet at its planetary-system barycentre. For Mercury and Venus this resolves to the body
        // centre on DE440 (measured 0.0000" offset), so the choice is harmless there and the mapping stays single-form.
        { CelestialBody.Mercury, "MERCURY BARYCENTER", true },
        { CelestialBody.Venus, "VENUS BARYCENTER", true },

        // The outer three have no body centre in DE440 - 499/599/699 answer SPICE(SPKINSUFFDATA) - so they are
        // requested at their planetary-system barycentres.
        { CelestialBody.Mars, "MARS BARYCENTER", true },
        { CelestialBody.Jupiter, "JUPITER BARYCENTER", true },
        { CelestialBody.Saturn, "SATURN BARYCENTER", true },
    };

    [Theory]
    [MemberData(nameof(ExpectedMapping))]
    public void The_provider_requests_the_declared_target_for_each_body(
        CelestialBody body, string expectedTarget, bool expectedBarycentric)
    {
        Assert.Equal(expectedTarget, SpiceConventions.TargetName(body));
        Assert.Equal(expectedBarycentric, SpiceConventions.RequestsBarycentre(body));
    }

    [Fact]
    public void No_planet_requests_a_body_centre_that_de440_does_not_carry()
    {
        // The specific defect: 499, 599 and 699 answer SPICE(SPKINSUFFDATA) on the provisioned kernel. A planet whose
        // target is a bare body-centre name would reintroduce it.
        string[] uncoveredCentres = ["MARS", "JUPITER", "SATURN"];

        foreach (var body in new[] { CelestialBody.Mars, CelestialBody.Jupiter, CelestialBody.Saturn })
        {
            var target = SpiceConventions.TargetName(body);
            Assert.DoesNotContain(target, uncoveredCentres);
            Assert.Contains("BARYCENTER", target, StringComparison.Ordinal);
            Assert.True(SpiceConventions.RequestsBarycentre(body));
        }
    }

    [Fact]
    public void A_body_outside_the_mapping_is_refused_rather_than_defaulted()
    {
        // No silent fallback to a nearby body: an unmapped body must fail loudly.
        Assert.Throws<AstronomyNotSupportedException>(() => SpiceConventions.TargetName((CelestialBody)9999));
    }
}
