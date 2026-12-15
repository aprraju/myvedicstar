using System.Security.Claims;
using Microsoft.Extensions.DependencyInjection;
using MyVedicStar.Kundali.Business;
using MyVedicStar.Kundali.Shared;
using MyVedicStar.VedicProfiles.Shared;
using NSubstitute;

namespace MyVedicStar.Kundali.Tests.Unit;

/// <summary>
/// api#319 follow-up: the partial-data state from api#318 (Sun and Moon publish signs at their 0.01 arcsec reference
/// precision; Mercury-Saturn remain withheld as unvalidated-reference). What does the remedies section look like
/// when only two grahas are published?
/// </summary>
public sealed class RemedyPartialPublicationTests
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
    private static readonly string[] PublishedGrahas = ["Sun", "Moon"];
    private static readonly string[] WithheldGrahas =
        ["Mars", "Mercury", "Jupiter", "Venus", "Saturn", "Rahu", "Ketu"];

    public RemedyPartialPublicationTests()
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

    /// <summary>The partial state: Sun and Moon publish a sign; the five planets plus the nodes are withheld.</summary>
    private void EnginePublishesSunAndMoonOnly()
    {
        var positions = PublishedGrahas
            .Select(graha => new KundaliEngineGrahaPosition(graha, 12.5, "Aries", null))
            .Concat(WithheldGrahas.Select(graha => new KundaliEngineGrahaPosition(
                graha, null, null, "unvalidated-reference")))
            .ToArray();

        engine.Calculate(Arg.Any<KundaliEngineInput>()).Returns(new KundaliEngineResult(
            null, null, null, null, null, null, null, Array.Empty<KundaliEngineGap>(), positions));
    }

    [Fact]
    public async Task With_only_Sun_and_Moon_published_the_unsupported_entries_name_the_seven_withheld_grahas()
    {
        EnginePublishesSunAndMoonOnly();
        YogaReports([], []);

        var section = await facade.GetRemediesAsync(user, profileId, Token);

        var capability = section.Unsupported
            .Where(field => field.Reason == "unvalidated-reference")
            .ToArray();

        Assert.Equal(7, capability.Length);
        Assert.All(WithheldGrahas, graha =>
            Assert.Single(capability, field => field.Path == graha));
    }

    [Fact]
    public async Task Published_Sun_and_Moon_are_never_reported_as_unvalidated_reference()
    {
        // The defect the owner named: if the entries still call the published Sun/Moon unvalidated, that is a real
        // defect. A published graha cannot be an unsupported entry at its own path.
        EnginePublishesSunAndMoonOnly();
        YogaReports([], []);

        var section = await facade.GetRemediesAsync(user, profileId, Token);

        Assert.DoesNotContain(section.Unsupported, field => PublishedGrahas.Contains(field.Path));
    }

    [Fact]
    public async Task With_the_five_planets_withheld_the_findings_stay_not_evaluated_and_no_remedy_is_emitted()
    {
        // Sun and Moon publish, but the yoga rules still need Mars/Mercury/Jupiter - which are withheld. So every
        // finding remains NotEvaluated and RemedyEmission still emits nothing. The section is still empty; that is
        // still correct for the inputs that exist.
        EnginePublishesSunAndMoonOnly();
        YogaReports([], [Finding(CataloguedCode)]);

        var section = await facade.GetRemediesAsync(user, profileId, Token);

        Assert.Empty(section.Items);
        var reported = Assert.Single(section.Unsupported, field => field.Path == CataloguedCode);
        Assert.Equal("input-missing", reported.Reason);
    }
}
