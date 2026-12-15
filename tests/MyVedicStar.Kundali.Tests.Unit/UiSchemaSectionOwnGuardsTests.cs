using System.Security.Claims;
using System.Text.Json;
using MyVedicStar.API.Contracts;
using MyVedicStar.Kundali.Business;
using MyVedicStar.Kundali.Shared;
using MyVedicStar.VedicProfiles.Shared;
using NSubstitute;
using Xunit;

namespace MyVedicStar.Kundali.Tests.Unit;

/// <summary>
/// api#322 (api-developer3 slice): API-side payload guards for bala, dashas, overview and transits.
/// </summary>
/// <remarks>
/// Each test builds the response through the REAL facade, serialises with the API's camelCase policy and parses the
/// JSON with the real UI schema via node. No hand-built fixtures: the payload exercised is the one the UI receives.
/// </remarks>
public sealed class UiSchemaSectionOwnGuardsTests
{
    private static readonly JsonSerializerOptions ApiJson = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
    };

    private readonly ClaimsPrincipal user = new(new ClaimsIdentity([], "test"));
    private readonly Guid profileId = Guid.NewGuid();
    private readonly IKundaliProfileReader profiles = Substitute.For<IKundaliProfileReader>();
    private readonly IKundaliRepository repository = Substitute.For<IKundaliRepository>();
    private readonly IKundaliAlertRepository alerts = Substitute.For<IKundaliAlertRepository>();
    private readonly IKundaliAstronomyMetadataReader metadata = Substitute.For<IKundaliAstronomyMetadataReader>();
    private readonly IKundaliCalculationEngine engine = Substitute.For<IKundaliCalculationEngine>();
    private readonly IKundaliShadbalaRules shadbala = Substitute.For<IKundaliShadbalaRules>();
    private readonly IKundaliFacade facade;
    private static readonly CancellationToken Token = CancellationToken.None;

    public UiSchemaSectionOwnGuardsTests()
    {
        profiles.GetRegisteredAccountIdAsync(user, Token).Returns(Guid.NewGuid());
        profiles.GetSnapshotAsync(user, profileId, Token).Returns(
            new KundaliInputSnapshot(new DateOnly(1990, 4, 12), BirthTimeMode.Known, new TimeOnly(6, 15, 0),
                new TimeOnly(6, 15, 0), new TimeOnly(6, 15, 0), 13.0827m, 80.2707m, "Asia/Kolkata", 1));
        profiles.GetDisplayAsync(user, profileId, Token).Returns(new KundaliProfileDisplay("Test",
            new DateOnly(1990, 4, 12), BirthTimeMode.Known, new TimeOnly(6, 15, 0), new TimeOnly(6, 15, 0),
            new TimeOnly(6, 15, 0), "Chennai", 13.0827m, 80.2707m, "Asia/Kolkata"));
        profiles.GetAyanamsaAsync(user, Token).Returns("Lahiri");
        metadata.GetAsync(user, Token).Returns(new KundaliAstronomyMetadata("analytical", "analytical", "Lahiri",
            "WholeSign", "Mean", "Sidereal"));
        engine.Calculate(Arg.Any<KundaliEngineInput>())
            .Returns(new KundaliEngineResult(null, null, null, null, null, null, null,
                Array.Empty<KundaliEngineGap>()));

        // The facade also calls CalculateDashaTimeline and CalculateTransits; both are stubbed with the withheld
        // shape (empty sequence, no positions, the engine gap that says why) so the desk answers rather than nulls.
        engine.CalculateDashaTimeline(Arg.Any<KundaliDashaQuery>())
            .Returns(new KundaliEngineDashaTimeline(null, [], [], null, null,
                Array.Empty<KundaliEngineGap>(), []));
        engine.CalculateTransits(Arg.Any<KundaliTransitQuery>())
            .Returns(new KundaliEngineTransits("", [], "", [], null,
                Array.Empty<KundaliEngineGap>()));

        // The withheld shape is the first-answer state: the engine produced no positions, so Shadbala is withheld.
        shadbala.RulesVersion.Returns("test-rules-1");
        shadbala.Unit.Returns("rupas");
        shadbala.ScoredPlanets.Returns(Array.Empty<string>());

        // GetOverviewAsync reads every rule set's RulesVersion to build the cache key, so ashtakavarga and yoga
        // rules must be registered too - otherwise the facade throws before a response exists and the guard would
        // be testing the harness, not the payload.
        var ashtakavarga = Substitute.For<IKundaliAshtakavargaRules>();
        ashtakavarga.RulesVersion.Returns("test-ashtakavarga-1");
        ashtakavarga.ScoredPlanets.Returns(Array.Empty<string>());

        var yoga = Substitute.For<IKundaliYogaRules>();
        yoga.RulesVersion.Returns("test-yogas-1");
        yoga.Statuses.Returns(Array.Empty<string>());
        yoga.Catalogue.Returns(Array.Empty<string>());
        yoga.Evaluate(Arg.Any<IReadOnlyDictionary<string, int>>())
            .Returns(new KundaliYogaEvaluation("test-yogas-1", [], []));

        facade = KundaliTestProvider.Create()
            .With(profiles).With(repository).With(alerts).With(metadata).With(engine)
            .With<IKundaliShadbalaRules>(shadbala)
            .With(ashtakavarga)
            .With(yoga)
            .With(Substitute.For<IKundaliResultCache>())
            .BuildFacade();
    }

    [Fact]
    public async Task Bala_serialises_to_what_the_UI_schema_accepts()
    {
        var section = await facade.GetBalaAsync(user, profileId, Token);
        var json = JsonSerializer.Serialize(KundaliBalaResponse.From(section), ApiJson);
        UiContractConformanceTests.AssertUiSchemaAccepts(
            "kundali-bala.ts", "kundaliBalaSchema", json, "bala-withheld");
    }

    [Fact]
    public async Task Dashas_serialises_to_what_the_UI_schema_accepts()
    {
        var timeline = await facade.GetDashasAsync(user, profileId, "vimshottari", null, Token);
        var json = JsonSerializer.Serialize(KundaliDashaTimelineResponse.From(timeline), ApiJson);
        UiContractConformanceTests.AssertUiSchemaAccepts(
            "kundali-dashas.ts", "kundaliDashaTimelineSchema", json, "dashas");
    }

    [Fact]
    public async Task Overview_serialises_to_what_the_UI_schema_accepts()
    {
        var overview = await facade.GetOverviewAsync(user, profileId, Token);
        var json = JsonSerializer.Serialize(KundaliOverviewResponse.From(overview), ApiJson);
        UiContractConformanceTests.AssertUiSchemaAccepts(
            "kundali-overview.ts", "kundaliOverviewSchema", json, "overview");
    }

    [Fact]
    public async Task Transits_serialises_to_what_the_UI_schema_accepts()
    {
        var transits = await facade.GetTransitsAsync(user, profileId, null, null, Token);
        var json = JsonSerializer.Serialize(KundaliTransitsSectionResponse.From(transits), ApiJson);
        UiContractConformanceTests.AssertUiSchemaAccepts(
            "kundali-transits.ts", "kundaliTransitsSectionSchema", json, "transits");
    }
}
