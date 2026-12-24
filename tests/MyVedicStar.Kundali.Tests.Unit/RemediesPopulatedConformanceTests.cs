using System.Security.Claims;
using System.Text.Json;
using MyVedicStar.API.Contracts;
using MyVedicStar.Kundali.Business;
using MyVedicStar.Kundali.Shared;
using MyVedicStar.VedicProfiles.Shared;
using NSubstitute;

namespace MyVedicStar.Kundali.Tests.Unit;

/// <summary>
/// api#322 follow-up: the remedies conformance guard in <see cref="UiSchemaSectionGuardsTests"/> stubs
/// `yoga.Evaluate` with EMPTY buckets, so it only ever parses the empty `items` shape. The schema's populated
/// branch - `kundaliRemedySchema` (findingCode, findingStatus, category, suggestion, tradition) - is
/// never exercised. This file drives the production path with an Evaluated finding and asserts the populated
/// payload parses.
/// </summary>
public sealed class RemediesPopulatedConformanceTests
{
    private static readonly JsonSerializerOptions ApiJson = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
    };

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

    /// <summary>The only catalogue entry today; an Evaluated finding for it produces a populated item.</summary>
    private const string CataloguedCode = "unclassified";

    public RemediesPopulatedConformanceTests()
    {
        profiles.GetRegisteredAccountIdAsync(user, Token).Returns(accountId);
        profiles.GetAyanamsaAsync(user, Token).Returns("Lahiri");
        metadata.GetAsync(user, Token).Returns(new KundaliAstronomyMetadata(
            "analytical", "analytical", "Lahiri", "WholeSign", "Mean", "Sidereal"));
        profiles.GetDisplayAsync(user, profileId, Token).Returns(new KundaliProfileDisplay(
            "Test Person", new DateOnly(1990, 3, 15), BirthTimeMode.Known,
            new TimeOnly(6, 45), null, null, "London", 51.5m, -0.12m, "Europe/London"));

        engine.Calculate(Arg.Any<KundaliEngineInput>()).Returns(new KundaliEngineResult(
            null, null, null, null, null, null, null, Array.Empty<KundaliEngineGap>(),
            [new KundaliEngineGrahaPosition("Sun", 12.5, "Aries", null)]));

        yoga.RulesVersion.Returns("test-rules-1");

        facade = KundaliTestProvider.Create()
            .With(profiles)
            .With(repository)
            .With(metadata)
            .With<IKundaliCalculationEngine>(engine)
            .With<IKundaliYogaRules>(yoga)
            .With(Substitute.For<IKundaliResultCache>())
            .BuildFacade();
    }

    private static KundaliYogaResult Finding(string code) =>
        new(code, code, "chart", "present", [], [], [], [], [], true, null, []);

    [Fact]
    public async Task A_populated_remedies_section_serialises_to_what_the_UI_schema_accepts()
    {
        // The state the empty-bucket guard cannot see: one Evaluated finding whose code the catalogue carries.
        yoga.Evaluate(Arg.Any<IReadOnlyDictionary<string, int>>(), Arg.Any<IReadOnlyDictionary<string, double>>()).Returns(
            new KundaliYogaEvaluation("test-rules-1", [Finding(CataloguedCode)], []));

        var section = await facade.GetRemediesAsync(user, profileId, Token);

        // The production path really produced an item - otherwise this guard would be testing the empty shape again.
        Assert.NotEmpty(section.Items);
        var json = JsonSerializer.Serialize(KundaliRemediesResponse.From(section), ApiJson);
        UiContractConformanceTests.AssertUiSchemaAccepts(
            "kundali-remedies.ts", "kundaliRemediesSectionSchema", json, "remedies-populated");
    }

    [Fact]
    public async Task The_populated_item_carries_every_field_the_schema_requires()
    {
        // Field-level, so a missing/renamed field fails here with a readable message rather than as an opaque zod
        // issue string. The five fields are the schema's required set (kundaliRemedySchema).
        yoga.Evaluate(Arg.Any<IReadOnlyDictionary<string, int>>(), Arg.Any<IReadOnlyDictionary<string, double>>()).Returns(
            new KundaliYogaEvaluation("test-rules-1", [Finding(CataloguedCode)], []));

        var section = await facade.GetRemediesAsync(user, profileId, Token);
        using var document = JsonDocument.Parse(JsonSerializer.Serialize(KundaliRemediesResponse.From(section), ApiJson));
        var item = document.RootElement.GetProperty("items")[0];

        foreach (var field in new[]
        {
            "findingCode", "findingStatus", "category", "suggestion", "tradition",
        })
        {
            Assert.True(item.TryGetProperty(field, out var value) && value.GetString() is not null,
                $"populated remedy is missing required field '{field}'");
        }

        // Findings without a remedy, and the internal reasons for that, are not published.
        Assert.False(document.RootElement.TryGetProperty("unsupported", out _), "remedies must not publish `unsupported`");

        // Owner decision "I do not want any cited sources": the catalogue's reference never leaves Star.
        Assert.False(item.TryGetProperty("reference", out _), "a remedy item must not publish its reference");
    }
}
