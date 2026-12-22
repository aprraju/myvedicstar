using MyVedicStar.Kundali.Calculation;

namespace MyVedicStar.Kundali.Tests.Unit;

/// <summary>
/// Kaal Sarp judged by longitude (rules version <c>yogas-classical-3</c>): a graha sharing a sign with a node is placed on
/// the side of the Rahu-Ketu axis its degree puts it on, not on the side its sign would.
/// </summary>
public sealed class KaalSarpByDegreeTests
{
    private static Yogas.Assessment KaalSarp(Dictionary<string, double> longitudes) =>
        Yogas.Evaluate(longitudes.ToDictionary(pair => pair.Key, pair => KundaliEngine.SignOf(pair.Value),
                StringComparer.Ordinal), longitudes)
            .Assessments.Single(assessment => assessment.Code == "kaal-sarp");

    /// <summary>Rahu at Aries 15°, Ketu at Libra 15°; the seven grahas as given.</summary>
    private static Dictionary<string, double> Chart(double sun, double moon, double mars, double mercury,
        double jupiter, double venus, double saturn) => new(StringComparer.Ordinal)
    {
        ["Sun"] = sun, ["Moon"] = moon, ["Mars"] = mars, ["Mercury"] = mercury, ["Jupiter"] = jupiter,
        ["Venus"] = venus, ["Saturn"] = saturn, ["Rahu"] = 15.0, ["Ketu"] = 195.0
    };

    [Fact]
    public void A_graha_in_rahus_sign_but_behind_rahu_is_on_the_ketu_side()
    {
        // Sun at Aries 10° is 5° behind Rahu: the arc from Rahu is 355°, inside Ketu->Rahu. The other six sit from Libra
        // 20° to Pisces. By sign the Sun shared Rahu's sign and was counted on the Rahu side, so the old rule said "both
        // sides"; by degree all seven are hemmed between Ketu and Rahu.
        var assessment = KaalSarp(Chart(sun: 10, moon: 200, mars: 230, mercury: 260, jupiter: 300, venus: 330,
            saturn: 350));

        Assert.Equal(Yogas.Statuses.Satisfied, assessment.Status);
        Assert.Contains("between Ketu and Rahu", Assert.Single(assessment.Supporting));
        Assert.True(assessment.Complete);
    }

    [Fact]
    public void A_graha_in_rahus_sign_but_behind_rahu_breaks_a_rahu_side_hemming()
    {
        // The mirror case. Moon to Saturn lie in Taurus..Virgo (Rahu->Ketu); the Sun at Aries 10° is behind Rahu. The
        // sign rule counted Aries as Rahu's side and called this Kaal Sarp; by degree the Sun is across the axis.
        var assessment = KaalSarp(Chart(sun: 10, moon: 40, mars: 70, mercury: 100, jupiter: 130, venus: 160,
            saturn: 175));

        Assert.Equal(Yogas.Statuses.NotSatisfied, assessment.Status);
        Assert.Empty(assessment.Supporting);
    }

    [Fact]
    public void A_graha_ahead_of_rahu_in_the_same_sign_is_on_the_rahu_side()
    {
        // Sun at Aries 20°, 5° ahead of Rahu; the rest up to Libra 14°59' - one degree short of Ketu at Libra 15°.
        var assessment = KaalSarp(Chart(sun: 20, moon: 40, mars: 70, mercury: 100, jupiter: 130, venus: 160,
            saturn: 194));

        Assert.Equal(Yogas.Statuses.Satisfied, assessment.Status);
        Assert.Contains("between Rahu and Ketu", Assert.Single(assessment.Supporting));
    }

    [Fact]
    public void A_graha_in_ketus_sign_past_ketu_breaks_the_hemming()
    {
        // Saturn at Libra 16° is 1° past Ketu, so on the far side although it shares Ketu's sign.
        var assessment = KaalSarp(Chart(sun: 20, moon: 40, mars: 70, mercury: 100, jupiter: 130, venus: 160,
            saturn: 196));

        Assert.Equal(Yogas.Statuses.NotSatisfied, assessment.Status);
    }

    [Fact]
    public void A_graha_exactly_on_a_node_is_on_neither_side()
    {
        // "Strictly on one side": a graha on the axis itself is not hemmed in, and the opposing text names it.
        var assessment = KaalSarp(Chart(sun: 15, moon: 40, mars: 70, mercury: 100, jupiter: 130, venus: 160,
            saturn: 175));

        Assert.Equal(Yogas.Statuses.NotSatisfied, assessment.Status);
        Assert.Contains("Sun", Assert.Single(assessment.Opposing));
    }

    [Fact]
    public void Signs_without_longitudes_leave_kaal_sarp_indeterminate_rather_than_decided_by_sign()
    {
        var signs = Chart(20, 40, 70, 100, 130, 160, 175)
            .ToDictionary(pair => pair.Key, pair => KundaliEngine.SignOf(pair.Value), StringComparer.Ordinal);

        var assessment = Yogas.Evaluate(signs).Indeterminate.Single(candidate => candidate.Code == "kaal-sarp");

        Assert.Equal(Yogas.Statuses.Indeterminate, assessment.Status);
        Assert.Equal(9, assessment.UntestedComponents.Count);
    }

    [Fact]
    public void The_rule_set_version_was_bumped_so_cached_sign_based_verdicts_are_not_served()
    {
        Assert.Equal("yogas-classical-3", Yogas.RulesVersion);
    }
}
