using System.Security.Claims;
using MyVedicStar.Kundali.Business;
using MyVedicStar.Kundali.Shared;
using MyVedicStar.VedicProfiles.Shared;
using NSubstitute;

namespace MyVedicStar.Kundali.Tests.Unit;

/// <summary>
/// api#318 partial data landed: Sun and Moon publish a Sign, Mercury-Saturn and both nodes stay withheld.
/// This pins what the remedies section must report in that partial state - the shape the per-graha capability
/// path produces when the nine grahas are NOT all withheld. The failing-symptom this guards against is entries
/// still calling the published Sun/Moon "unvalidated-reference".
/// </summary>
public sealed class RemedyPartialDataGuardTests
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

    private static readonly string[] Published = ["Sun", "Moon"];
    private static readonly string[] Withheld = ["Mars", "Mercury", "Jupiter", "Venus", "Saturn", "Rahu", "Ketu"];

    public RemedyPartialDataGuardTests()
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
        yoga.Evaluate(Arg.Any<IReadOnlyDictionary<string, int>>(), Arg.Any<IReadOnlyDictionary<string, double>>()).Returns(
            new KundaliYogaEvaluation("test-rules-1", evaluated, notEvaluated));
    }

    private static KundaliYogaResult Finding(string code) =>
        new(code, code, "chart", "present", [], [], [], [], [], true, null, []);

    /// <summary>The partial state: Sun and Moon carry a sign; the other seven withhold.</summary>
    private void EnginePublishesOnlySunAndMoon()
    {
        var positions = Published
            .Select(graha => new KundaliEngineGrahaPosition(graha, 12.5, "Aries", null))
            .Concat(Withheld.Select(graha => new KundaliEngineGrahaPosition(
                graha, null, null, "unvalidated-reference")))
            .ToArray();

        engine.Calculate(Arg.Any<KundaliEngineInput>()).Returns(new KundaliEngineResult(
            null, null, null, null, null, null, null, Array.Empty<KundaliEngineGap>(), positions));
    }

    [Fact]
    public async Task In_the_partial_state_the_unsupported_entries_name_only_the_seven_withheld_grahas()
    {
        EnginePublishesOnlySunAndMoon();
        YogaReports([], [Finding("unclassified")]);

        var section = await facade.GetRemediesAsync(user, profileId, Token);

        var capability = section.Unsupported
            .Where(field => field.Reason == "unvalidated-reference")
            .ToArray();
        Assert.Equal(7, capability.Length);
        Assert.Equal(Withheld.OrderBy(x => x), capability.Select(f => f.Path).OrderBy(x => x));
    }

    [Fact]
    public async Task The_published_grahas_are_not_reported_as_unvalidated_reference()
    {
        EnginePublishesOnlySunAndMoon();
        YogaReports([], [Finding("unclassified")]);

        var section = await facade.GetRemediesAsync(user, profileId, Token);

        Assert.DoesNotContain(section.Unsupported, field =>
            Published.Contains(field.Path) && field.Reason == "unvalidated-reference");
    }

    [Fact]
    public async Task With_the_partial_state_remedies_still_emit_nothing()
    {
        // Sun and Moon are published, but all six yoga rules require at least one of the seven withheld grahas
        // (kenmudruma needs all seven), so every finding stays NotEvaluated and nothing is emitted.
        EnginePublishesOnlySunAndMoon();
        YogaReports([], [Finding("unclassified")]);

        var section = await facade.GetRemediesAsync(user, profileId, Token);

        Assert.Empty(section.Items);
        Assert.Contains(section.Unsupported, field => field.Path == "unclassified" && field.Reason == "input-missing");
    }
}
