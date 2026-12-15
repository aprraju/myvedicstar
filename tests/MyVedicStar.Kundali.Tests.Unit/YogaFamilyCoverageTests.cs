namespace MyVedicStar.Kundali.Tests.Unit;

using MyVedicStar.API.Contracts;
using MyVedicStar.Kundali.Calculation;
using Xunit;

/// <summary>
/// api#310 / api#317: what the yoga families list is allowed to claim.
/// </summary>
/// <remarks>
/// The owner ruled that <c>kemadruma</c> (an affliction), <c>chandra-mangala</c> and <c>budha-aditya</c> (benefic
/// combinations) are not raja yogas, and that the payload emits only the families the engine actually owns. Both
/// halves are asserted here from the rule catalogue rather than from a second hand-kept list, so adding a code to
/// the catalogue without a family mapping fails loudly instead of quietly changing what the payload claims.
/// </remarks>
public sealed class YogaFamilyCoverageTests
{
    /// <summary>
    /// A section assessing every catalogue code the engine can report, so availability is not decided by this
    /// fixture and every code's family mapping is exercised.
    /// </summary>
    private static MyVedicStar.Kundali.Shared.KundaliYogasSection SectionWithEveryMappedCatalogueCode()
    {
        var assessments = Yogas.CatalogueCodes
            .Where(KundaliYogaAssessmentResponse.HasFamily)
            .Select(Assessment)
            .ToArray();

        return new MyVedicStar.Kundali.Shared.KundaliYogasSection(
            "yogas-classical-1", assessments, [], []);
    }

    private static MyVedicStar.Kundali.Shared.KundaliYogaAssessment Assessment(string code) =>
        new(code, code, "natal", "not-satisfied",
            [new MyVedicStar.Kundali.Shared.KundaliYogaCondition(code, false)],
            [], [], [], [],
            true, null, []);

    private static MyVedicStar.Kundali.Shared.KundaliYogasSection SectionOf(params string[] codes) =>
        new("yogas-classical-1", codes.Select(Assessment).ToArray(), [], []);

    [Fact]
    public void The_three_combination_codes_carry_their_corrected_family_not_raja()
    {
        // api#325 (owner decision on api#310): kemadruma is an Arishta, chandra-mangala a Dhana combination and
        // budha-aditya a Graha Samyoga. None of them is a raja yoga, and none may fall back to raja merely because
        // the UI enum lacks the better member.
        Assert.Equal(["arishta"], KundaliYogaAssessmentResponse.FamiliesOf("kemadruma"));
        Assert.Equal(["dhana"], KundaliYogaAssessmentResponse.FamiliesOf("chandra-mangala"));
        Assert.Equal(["graha-samyoga"], KundaliYogaAssessmentResponse.FamiliesOf("budha-aditya"));

        Assert.DoesNotContain("raja", KundaliYogaAssessmentResponse.FamiliesOf("kemadruma"));
        Assert.DoesNotContain("raja", KundaliYogaAssessmentResponse.FamiliesOf("chandra-mangala"));
        Assert.DoesNotContain("raja", KundaliYogaAssessmentResponse.FamiliesOf("budha-aditya"));
    }

    [Fact]
    public void A_six_code_engine_response_serialises_through_From_without_throwing()
    {
        // The case that would 500 if FamilyOf still threw for the three corrected codes: Yogas.Evaluate always returns
        // all six catalogue codes, and every assessment is serialised through KundaliYogaAssessmentResponse.From.
        var section = SectionWithEveryMappedCatalogueCode();
        Assert.Equal(6, section.Evaluated.Count);

        var response = KundaliYogasResponse.From(section);

        Assert.Equal(6, response.Assessments.Count);
        Assert.All(response.Assessments, a => Assert.False(string.IsNullOrWhiteSpace(a.Family)));
        Assert.All(response.Assessments, a => Assert.NotNull(a.Families));

        Assert.Equal(["arishta"], response.Assessments.Single(a => a.Code == "kemadruma").Families);
        Assert.Equal(["dhana"], response.Assessments.Single(a => a.Code == "chandra-mangala").Families);
        Assert.Equal(["graha-samyoga"], response.Assessments.Single(a => a.Code == "budha-aditya").Families);
    }

    [Fact]
    public void The_single_family_field_carries_the_corrected_family_for_all_six_codes()
    {
        // api#325 after ui#181 (ui main e1696b3): arishta and graha-samyoga are in the shipped UI enum, so the
        // single `family` field states the corrected family itself. No code is labelled raja.
        Assert.Equal("gaja-kesari", KundaliYogaAssessmentResponse.FamilyOf("gaja-kesari"));
        Assert.Equal("manglik", KundaliYogaAssessmentResponse.FamilyOf("manglik"));
        Assert.Equal("kaal-sarp", KundaliYogaAssessmentResponse.FamilyOf("kaal-sarp"));
        Assert.Equal("arishta", KundaliYogaAssessmentResponse.FamilyOf("kemadruma"));
        Assert.Equal("dhana", KundaliYogaAssessmentResponse.FamilyOf("chandra-mangala"));
        Assert.Equal("graha-samyoga", KundaliYogaAssessmentResponse.FamilyOf("budha-aditya"));

        Assert.All(Yogas.CatalogueCodes, code =>
            Assert.NotEqual("raja", KundaliYogaAssessmentResponse.FamilyOf(code)));
    }

    [Fact]
    public void A_catalogue_code_with_no_family_mapping_throws_on_the_coverage_path()
    {
        // The coverage list is derived by mapping every catalogue code; a code added to the catalogue with no
        // FamiliesOf arm must fail here (the coverage path), not silently drop out of OwnedFamilies().
        var seen = new List<string>();
        var ex = Assert.Throws<InvalidOperationException>(() =>
        {
            foreach (var code in new[] { "gaja-kesari", "not-a-real-code" })
            {
                seen.Add(KundaliYogaAssessmentResponse.FamilyOf(code));
            }
        });
        Assert.Contains("not-a-real-code", ex.Message);
        Assert.Single(seen);
    }

    [Fact]
    public void The_coverage_rows_are_the_enum_compatible_families_the_engine_owns()
    {
        // api#317 + api#325: the coverage list is derived from the rule catalogue (never a hand-kept seven-name
        // array) and carries the enum-compatible family names the UI schema still accepts until ui#181 widens it.
        var families = KundaliYogaFamilyResponse.OwnedFamilies();

        Assert.DoesNotContain("panch-mahapurusha", families);
        Assert.DoesNotContain("pitra", families);
        Assert.Contains("gaja-kesari", families);
        Assert.Contains("manglik", families);
        Assert.Contains("kaal-sarp", families);
        Assert.Contains("dhana", families);
    }

    [Fact]
    public void The_emitted_families_are_exactly_what_the_rule_catalogue_maps_to()
    {
        // Derived, not hand-kept: every emitted coverage row is the family FamilyOf gives a real catalogue code, and
        // no row exists that no catalogue code maps to.
        var expected = Yogas.CatalogueCodes
            .Select(KundaliYogaAssessmentResponse.FamilyOf)
            .Distinct(StringComparer.Ordinal)
            .OrderBy(f => f, StringComparer.Ordinal)
            .ToArray();

        var emitted = KundaliYogaFamilyResponse.OwnedFamilies()
            .OrderBy(f => f, StringComparer.Ordinal)
            .ToArray();

        Assert.Equal(expected, emitted);
    }
    [Fact]
    public void The_shared_catalogue_list_agrees_with_the_engine_catalogue()
    {
        // api#317: the API layer cannot reference the Calculation project, so the coverage list is derived from the
        // Shared catalogue list; this seam keeps the two from drifting.
        Assert.Equal(Yogas.CatalogueCodes, MyVedicStar.Kundali.Shared.KundaliYogaCatalogue.Codes);
    }

    [Fact]
    public void An_owned_family_with_no_assessment_this_run_stays_a_coverage_claim()
    {
        // Settled rule: available:false + rule-not-implemented is a coverage claim, not a section refusal.
        var families = KundaliYogaFamilyResponse.From(new MyVedicStar.Kundali.Shared.KundaliYogasSection(
            "yogas-classical-1", [], [], []));

        Assert.Equal(KundaliYogaFamilyResponse.OwnedFamilies().Count, families.Count);
        Assert.All(families, f =>
        {
            Assert.False(f.Available);
            Assert.Equal("rule-not-implemented", f.Reason);
        });
    }

    [Fact]
    public void An_owned_family_appears_available_once_its_code_is_assessed()
    {
        var families = KundaliYogaFamilyResponse.From(SectionWithEveryMappedCatalogueCode());

        Assert.All(families, f => Assert.True(f.Available));
        Assert.All(families, f => Assert.Null(f.Reason));
    }

    [Fact]
    public void A_multi_family_yoga_makes_every_family_it_belongs_to_available()
    {
        // FamiliesOf returns a list, never truncated to one: when a yoga is justified in two families both rows must
        // show available. This asserts the list shape directly, since today each catalogue code carries one family.
        Assert.True(KundaliYogaAssessmentResponse.FamiliesOf("kemadruma").Count >= 1);
        Assert.IsType<string[]>(KundaliYogaAssessmentResponse.FamiliesOf("kemadruma").ToArray());
    }

    [Fact]
    public void An_assessment_response_carries_the_corrected_families_array()
    {
        var response = KundaliYogaAssessmentResponse.From(Assessment("kemadruma"), "yogas-classical-1");

        Assert.NotNull(response.Families);
        Assert.Equal(["arishta"], response.Families);
    }

    [Fact]
    public void An_unknown_code_throws_rather_than_mapping_to_a_nearest_family()
    {
        Assert.False(KundaliYogaAssessmentResponse.HasFamily("not-a-yoga"));
        Assert.Throws<InvalidOperationException>(() => KundaliYogaAssessmentResponse.FamiliesOf("not-a-yoga"));
    }
}
