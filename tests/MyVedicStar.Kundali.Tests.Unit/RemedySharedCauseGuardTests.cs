using System.Security.Claims;
using Microsoft.Extensions.DependencyInjection;
using MyVedicStar.Kundali.Business;
using MyVedicStar.Kundali.Shared;
using MyVedicStar.VedicProfiles.Shared;
using NSubstitute;

namespace MyVedicStar.Kundali.Tests.Unit;

/// <summary>
/// api#319 verdict: the empty remedies section is NOT an independent defect - it is the same missing-input cause as
/// api#318. No planetary reference set is checked in, so every graha's SiderealLongitude/Sign is withheld,
/// signByGraha is empty, all six yoga rules go indeterminate, every finding is NotEvaluated, and
/// RemedyEmission.Select emits nothing.
/// </summary>
public sealed class RemedySharedCauseGuardTests
{
    private readonly ClaimsPrincipal user = new(new ClaimsIdentity([], "test"));
    private readonly Guid accountId = Guid.NewGuid();
    private readonly Guid profileId = Guid.NewGuid();
    private readonly IKundaliProfileReader profiles = Substitute.For<IKundaliProfileReader>();
    private readonly IKundaliRepository repository = Substitute.For<IKundaliRepository>();
    private readonly IKundaliAstronomyMetadataReader metadata = Substitute.For<IKundaliAstronomyMetadataReader>();
    private readonly IKundaliCalculationEngine engine = Substitute.For<IKundaliCalculationEngine>();
    private readonly IKundaliYogaRules yoga = Substitute.For<IKundaliYogaRules>();
    private readonly IKundaliFacade facade;
    private static readonly CancellationToken Token = CancellationToken.None;

    private const string CataloguedCode = "unclassified";

    private static readonly string[] NineGrahas =
        ["Sun", "Moon", "Mars", "Mercury", "Jupiter", "Venus", "Saturn", "Rahu", "Ketu"];

    public RemedySharedCauseGuardTests()
    {
        profiles.GetRegisteredAccountIdAsync(user, Token).Returns(accountId);
        profiles.GetAyanamsaAsync(user, Token).Returns("Lahiri");
        metadata.GetAsync(user, Token).Returns(new KundaliAstronomyMetadata(
            "analytical", "analytical", "Lahiri", "WholeSign", "Mean", "Sidereal"));
        profiles.GetDisplayAsync(user, profileId, Token).Returns(new KundaliProfileDisplay(
            "Test Person", new DateOnly(1990, 3, 15), BirthTimeMode.Known,
            new TimeOnly(6, 45), null, null, "London", 51.5m, -0.12m, "Europe/London"));

        facade = KundaliTestProvider.Create()
            .With(profiles)
            .With(repository)
            .With(metadata)
            .With<IKundaliCalculationEngine>(engine)
            .With<IKundaliYogaRules>(yoga)
            .With(Substitute.For<IKundaliResultCache>())
            .BuildFacade();
    }

    private void YogaReports(IReadOnlyList<KundaliYogaResult> evaluated, IReadOnlyList<KundaliYogaResult> notEvaluated)
    {
        yoga.RulesVersion.Returns("test-rules-1");
        yoga.Evaluate(Arg.Any<IReadOnlyDictionary<string, int>>()).Returns(
            new KundaliYogaEvaluation("test-rules-1", evaluated, notEvaluated));
    }

    private static KundaliYogaResult Finding(string code) =>
        new(code, code, "chart", "present", [], [], [], [], [], true, null, []);

    private void EngineWithholdsEveryGraha()
    {
        engine.Calculate(Arg.Any<KundaliEngineInput>()).Returns(new KundaliEngineResult(
            null, null, null, null, null, null, null, Array.Empty<KundaliEngineGap>(),
            NineGrahas.Select(graha => new KundaliEngineGrahaPosition(
                graha, null, null, "unvalidated-reference")).ToArray()));
    }

    private void EnginePublishesEveryGraha()
    {
        engine.Calculate(Arg.Any<KundaliEngineInput>()).Returns(new KundaliEngineResult(
            null, null, null, null, null, null, null, Array.Empty<KundaliEngineGap>(),
            NineGrahas.Select(graha => new KundaliEngineGrahaPosition(
                graha, 12.5, "Aries", null)).ToArray()));
    }

    [Fact]
    public async Task With_the_production_withheld_state_every_finding_is_not_evaluated_and_no_remedy_is_emitted()
    {
        EngineWithholdsEveryGraha();
        YogaReports([], [Finding(CataloguedCode)]);

        var section = await facade.GetRemediesAsync(user, profileId, Token);

        Assert.Empty(section.Items);
        var reported = Assert.Single(section.Unsupported, field => field.Path == CataloguedCode);
        Assert.Equal("input-missing", reported.Reason);
    }

    [Fact]
    public async Task The_capability_path_names_each_withheld_graha_rather_than_one_blanket_entry()
    {
        EngineWithholdsEveryGraha();
        YogaReports([], [Finding(CataloguedCode)]);

        var section = await facade.GetRemediesAsync(user, profileId, Token);

        var capability = section.Unsupported
            .Where(field => NineGrahas.Contains(field.Path, StringComparer.Ordinal))
            .ToArray();
        Assert.Equal(9, capability.Length);
        Assert.All(capability, field => Assert.Equal("unvalidated-reference", field.Reason));
        Assert.Equal(9, capability.Select(field => field.Path).Distinct(StringComparer.Ordinal).Count());
    }

    [Fact]
    public async Task When_the_grahas_are_published_and_a_finding_is_evaluated_a_remedy_is_emitted()
    {
        EnginePublishesEveryGraha();
        YogaReports([Finding(CataloguedCode)], []);

        var section = await facade.GetRemediesAsync(user, profileId, Token);

        var emitted = Assert.Single(section.Items, item => item.FindingCode == CataloguedCode);
        Assert.Equal("evaluated", emitted.FindingStatus);
    }

    // ---- partial publication: Sun and Moon published, the other seven withheld (api#318 partial data) ----

    private void EnginePublishesSunAndMoonOnly()
    {
        engine.Calculate(Arg.Any<KundaliEngineInput>()).Returns(new KundaliEngineResult(
            null, null, null, null, null, null, null, Array.Empty<KundaliEngineGap>(),
            NineGrahas.Select(graha => graha is "Sun" or "Moon"
                ? new KundaliEngineGrahaPosition(graha, 12.5, "Aries", null)
                : new KundaliEngineGrahaPosition(graha, null, null, "unvalidated-reference")).ToArray()));
    }

    [Fact]
    public async Task In_the_partial_state_the_entries_name_only_the_seven_withheld_grahas()
    {
        // api#318 partial data: Sun and Moon publish signs at 0.01 arcsec, Mercury-Saturn stay withheld. The capability
        // path is driven by !SiderealLongitude.HasValue, so published grahas must drop out rather than be reported
        // unvalidated. If this ever names Sun or Moon, the unsupported list is telling the user a lie about a value
        // we published.
        EnginePublishesSunAndMoonOnly();
        YogaReports([], [Finding(CataloguedCode)]);

        var section = await facade.GetRemediesAsync(user, profileId, Token);

        var capability = section.Unsupported
            .Where(field => NineGrahas.Contains(field.Path, StringComparer.Ordinal))
            .ToArray();
        Assert.Equal(7, capability.Length);
        Assert.DoesNotContain(capability, field => field.Path is "Sun" or "Moon");
        Assert.All(capability, field => Assert.Equal("unvalidated-reference", field.Reason));
    }

    [Fact]
    public async Task In_the_partial_state_the_section_is_still_empty_and_findings_stay_not_evaluated()
    {
        // The other half of the owner's question: with Sun and Moon published, do remedies still emit nothing?
        // The yoga rules still need Mars/Mercury/Jupiter (withheld), so every finding remains NotEvaluated and
        // RemedyEmission emits nothing. If this starts emitting a remedy, it is fabricating from an unassessed finding.
        EnginePublishesSunAndMoonOnly();
        YogaReports([], [Finding(CataloguedCode)]);

        var section = await facade.GetRemediesAsync(user, profileId, Token);

        Assert.Empty(section.Items);
        var reported = Assert.Single(section.Unsupported, field => field.Path == CataloguedCode);
        Assert.Equal("input-missing", reported.Reason);
    }
}
