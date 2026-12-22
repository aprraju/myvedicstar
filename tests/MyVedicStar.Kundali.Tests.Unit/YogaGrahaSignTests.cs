using System.Security.Claims;
using MyVedicStar.Kundali.Business;
using MyVedicStar.Kundali.Shared;
using MyVedicStar.VedicProfiles.Shared;
using NSubstitute;

namespace MyVedicStar.Kundali.Tests.Unit;

/// <summary>
/// api#318. In production every yoga assessment reads "Cannot be determined" (indeterminate). This file pins the
/// production state so the cause is a recorded fact rather than a hypothesis: all nine grahas come back with a
/// longitude but a null Sign, the facade's signByGraha map is therefore empty, and Yogas.Evaluate returns six
/// indeterminate verdicts.
/// </summary>
public sealed class YogaGrahaSignTests
{
    private readonly ClaimsPrincipal user = new(new ClaimsIdentity([], "test"));
    private readonly Guid accountId = Guid.NewGuid();
    private readonly Guid profileId = Guid.NewGuid();
    private readonly IKundaliProfileReader profiles = Substitute.For<IKundaliProfileReader>();
    private readonly IKundaliRepository repository = Substitute.For<IKundaliRepository>();
    private readonly IKundaliAstronomyMetadataReader metadata = Substitute.For<IKundaliAstronomyMetadataReader>();
    private readonly IKundaliCalculationEngine engine = Substitute.For<IKundaliCalculationEngine>();
    private readonly IKundaliYogaRules yoga = Substitute.For<IKundaliYogaRules>();
    private static readonly CancellationToken Token = CancellationToken.None;

    private static readonly string[] NineGrahas =
    [
        "Sun", "Moon", "Mars", "Mercury", "Jupiter", "Venus", "Saturn", "Rahu", "Ketu"
    ];

    public YogaGrahaSignTests()
    {
        profiles.GetRegisteredAccountIdAsync(user, Token).Returns(accountId);
        profiles.GetAyanamsaAsync(user, Token).Returns("Lahiri");
        profiles.GetDisplayAsync(user, profileId, Token).Returns(new KundaliProfileDisplay(
            "Test Person", new DateOnly(1990, 3, 15), BirthTimeMode.Known,
            new TimeOnly(6, 45), null, null, "London", 51.5m, -0.12m, "Europe/London"));
        metadata.GetAsync(user, Token).Returns(new KundaliAstronomyMetadata(
            "analytical", "analytical", "Lahiri", "WholeSign", "Mean", "Sidereal"));
    }

    /// <summary>Builds the facade with a supplied engine result and the REAL yoga catalogue behind the port.</summary>
    private IKundaliFacade FacadeWith(KundaliEngineResult result)
    {
        engine.Calculate(Arg.Any<KundaliEngineInput>()).Returns(result);
        yoga.RulesVersion.Returns(MyVedicStar.Kundali.Calculation.Yogas.RulesVersion);
        yoga.Evaluate(Arg.Any<IReadOnlyDictionary<string, int>>(), Arg.Any<IReadOnlyDictionary<string, double>>()).Returns(call =>
        {
            var evaluated = MyVedicStar.Kundali.Calculation.Yogas.Evaluate(call.Arg<IReadOnlyDictionary<string, int>>(),
                call.Arg<IReadOnlyDictionary<string, double>>());
            return new KundaliYogaEvaluation(
                evaluated.RulesVersion,
                evaluated.Assessments.Select(MapCalculated).ToArray(),
                evaluated.Indeterminate.Select(MapCalculated).ToArray());
        });

        return KundaliTestProvider.Create()
            .With(profiles)
            .With(repository)
            .With(metadata)
            .With<IKundaliCalculationEngine>(engine)
            .With<IKundaliYogaRules>(yoga)
            .With(Substitute.For<IKundaliResultCache>())
            .BuildFacade();
    }

    private static KundaliYogaResult MapCalculated(
        MyVedicStar.Kundali.Calculation.Yogas.Assessment assessment) =>
        new(assessment.Code, assessment.Name, assessment.Scope, assessment.Status,
            assessment.Conditions
                .Select(condition => new KundaliYogaConditionResult(condition.Text, condition.Truth))
                .ToArray(),
            assessment.Supporting, assessment.Opposing, assessment.Exceptions, assessment.Cancellations,
            assessment.Complete, assessment.Reason, assessment.UntestedComponents);

    private static KundaliEngineResult WithheldSigns() => new(
        SiderealSunLongitude: 0d,
        SiderealMoonLongitude: 0d,
        SunSign: null,
        MoonSign: null,
        VimshottariMahadashas: null,
        YoginiPeriods: null,
        CharaSignPeriods: null,
        Gaps: Array.Empty<KundaliEngineGap>(),
        GrahaPositions: NineGrahas
            .Select(graha => new KundaliEngineGrahaPosition(graha, SiderealLongitude: 10d, Sign: null,
                Reason: KundaliUnsupportedReasons.UnvalidatedReference))
            .ToArray());

    private static KundaliEngineResult PublishedSigns() => new(
        SiderealSunLongitude: 0d,
        SiderealMoonLongitude: 0d,
        SunSign: 0,
        MoonSign: 0,
        VimshottariMahadashas: null,
        YoginiPeriods: null,
        CharaSignPeriods: null,
        Gaps: Array.Empty<KundaliEngineGap>(),
        GrahaPositions: NineGrahas
            .Select(graha => new KundaliEngineGrahaPosition(graha, SiderealLongitude: 10d, Sign: "Aries",
                Reason: null))
            .ToArray());

    [Fact]
    public async Task The_production_state_of_nine_withheld_signs_yields_no_evaluated_yoga()
    {
        // This is the reported symptom. Nine grahas carry a longitude and a null Sign, so the facade's
        // signByGraha map is empty and no rule can be tested. Six indeterminate verdicts is the honest result -
        // it is what the section must say until a planetary reference set is checked in.
        var facade = FacadeWith(WithheldSigns());

        var section = await facade.GetYogasAsync(user, profileId, Token);

        Assert.Empty(section.Evaluated);
        Assert.Equal(6, section.NotEvaluated.Count);
        Assert.All(section.NotEvaluated, assessment =>
        {
            Assert.Equal("indeterminate", assessment.Status);
            Assert.NotEqual("satisfied", assessment.Status);
            Assert.NotEqual("not-satisfied", assessment.Status);
        });
        // The section still reports its reason set: the NotEvaluated list and the withheld grahas are named.
        Assert.Contains(section.Unsupported, field =>
            field.Reason == KundaliUnsupportedReasons.UnvalidatedReference);
    }

    [Fact]
    public async Task Published_signs_for_all_nine_grahas_produce_evaluated_verdicts()
    {
        // Falsification: if the same chart is given signs, the map is no longer empty and the six verdicts are
        // evaluated. This is what distinguishes cause (b) from cause (a): the code path is intact, only the
        // reference data is missing.
        var facade = FacadeWith(PublishedSigns());

        var section = await facade.GetYogasAsync(user, profileId, Token);

        Assert.NotEmpty(section.Evaluated);
        Assert.All(section.Evaluated, assessment => Assert.NotEqual("indeterminate", assessment.Status));
    }

    /// <summary>The deployed state after api#318: Sun and Moon references are checked in, the five planets are not.</summary>
    private static KundaliEngineResult SunAndMoonPublished() => new(
        SiderealSunLongitude: 0d,
        SiderealMoonLongitude: 0d,
        SunSign: 0,
        MoonSign: 0,
        VimshottariMahadashas: null,
        YoginiPeriods: null,
        CharaSignPeriods: null,
        Gaps: Array.Empty<KundaliEngineGap>(),
        GrahaPositions: NineGrahas
            .Select(graha => graha is "Sun" or "Moon"
                ? new KundaliEngineGrahaPosition(graha, SiderealLongitude: 10d, Sign: "Aries", Reason: null)
                : new KundaliEngineGrahaPosition(graha, SiderealLongitude: null, Sign: null,
                    Reason: KundaliUnsupportedReasons.UnvalidatedReference))
            .ToArray());

    [Fact]
    public async Task With_Sun_and_Moon_published_the_section_names_fewer_withheld_grahas()
    {
        // api#318, deployed state: the reference set covers Sun and Moon only. The section must stop naming every
        // graha as unvalidated - it should name the seven planets, not nine, and the per-assessment reasons should no
        // longer list Moon as an untested component.
        var facade = FacadeWith(SunAndMoonPublished());

        var section = await facade.GetYogasAsync(user, profileId, Token);

        var withheld = section.Unsupported
            .Where(field => field.Reason == KundaliUnsupportedReasons.UnvalidatedReference)
            .Select(field => field.Path)
            .ToArray();
        Assert.DoesNotContain("Sun", withheld);
        Assert.DoesNotContain("Moon", withheld);
        Assert.Equal(7, withheld.Count(path => NineGrahas.Contains(path)));

        var gaja = section.NotEvaluated.Single(assessment => assessment.Code == "gaja-kesari");
        Assert.Contains("Placement of Jupiter", gaja.UntestedComponents);
        Assert.DoesNotContain("Placement of Moon", gaja.UntestedComponents);
    }
}
