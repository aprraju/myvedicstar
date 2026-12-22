using System.Security.Claims;
using System.Text.Json;
using MyVedicStar.API.Contracts;
using MyVedicStar.Kundali.Business;
using MyVedicStar.Kundali.Shared;
using MyVedicStar.Shared.Exceptions;
using MyVedicStar.VedicProfiles.Shared;
using NSubstitute;
using Xunit;

namespace MyVedicStar.Kundali.Tests.Unit;

public sealed class UiSchemaChartsTests
{
    private static readonly JsonSerializerOptions ApiJson = new() { PropertyNamingPolicy = JsonNamingPolicy.CamelCase };
    private readonly ClaimsPrincipal user = new(new ClaimsIdentity([], "test"));
    private readonly Guid profileId = Guid.NewGuid();
    private readonly IKundaliProfileReader profiles = Substitute.For<IKundaliProfileReader>();
    private readonly IKundaliRepository repository = Substitute.For<IKundaliRepository>();
    private readonly IKundaliAlertRepository alerts = Substitute.For<IKundaliAlertRepository>();
    private readonly IKundaliAstronomyMetadataReader metadata = Substitute.For<IKundaliAstronomyMetadataReader>();
    private readonly IKundaliCalculationEngine engine;
    private readonly IKundaliFacade facade;
    private static readonly CancellationToken Token = CancellationToken.None;

    public UiSchemaChartsTests()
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
        engine = Substitute.For<IKundaliCalculationEngine>();
        engine.Calculate(Arg.Any<KundaliEngineInput>())
            .Returns(new KundaliEngineResult(null, null, null, null, null, null, null, Array.Empty<KundaliEngineGap>()));
        facade = KundaliTestProvider.Create()
            .With(profiles).With(repository).With(alerts).With(metadata).With(engine)
            .With(Substitute.For<IKundaliResultCache>())
            // The real rules, so a placed graha's dignity, aspects and divisional sign are what production computes.
            .With<IKundaliDignityRules>(new CalculationDignityRules())
            .With<IKundaliDivisionalMapper>(new CalculationDivisionalMapper())
            .BuildFacade();
    }

    [Fact]
    public async Task Charts_section_serialises_to_what_the_UI_schema_accepts()
    {
        var section = await facade.GetChartsAsync(user, profileId, 9, Token);
        var json = JsonSerializer.Serialize(KundaliChartsSectionResponse.From(section), ApiJson);
        UiContractConformanceTests.AssertUiSchemaAccepts(
            "kundali-charts.ts", "divisionalChartResponseSchema", json, "charts-d9");
        using var doc = JsonDocument.Parse(json);
        Assert.Equal("D9", doc.RootElement.GetProperty("divisional").GetString());
    }

    [Fact]
    public async Task A_chart_with_placements_is_computed_and_parses()
    {
        // Production returned status "validated" with reason null, which the UI rejects on both counts; the
        // withheld-only test above could never produce it.
        engine.Calculate(Arg.Any<KundaliEngineInput>()).Returns(new KundaliEngineResult(293.7857, 327.8196, 9, 10,
            null, null, null, Array.Empty<KundaliEngineGap>()));

        var section = await facade.GetChartsAsync(user, profileId, 1, Token);
        var json = JsonSerializer.Serialize(KundaliChartsSectionResponse.From(section), ApiJson);

        UiContractConformanceTests.AssertUiSchemaAccepts(
            "kundali-charts.ts", "divisionalChartResponseSchema", json, "charts-d1-placed");
        using var doc = JsonDocument.Parse(json);
        var precision = doc.RootElement.GetProperty("precision");
        Assert.Equal("computed", precision.GetProperty("status").GetString());
        Assert.False(precision.TryGetProperty("reason", out _));
    }

    [Theory]
    [InlineData(1, "D1")] [InlineData(2, "D2")] [InlineData(3, "D3")] [InlineData(7, "D7")]
    [InlineData(9, "D9")] [InlineData(10, "D10")] [InlineData(12, "D12")] [InlineData(30, "D30")]
    [InlineData(60, "D60")]
    public void Each_supported_division_maps_to_the_enum_string(int divisional, string expected)
    {
        Assert.Equal(expected, KundaliChartsSectionResponse.DivisionalName(divisional));
    }

    [Theory]
    [InlineData(4)] [InlineData(16)] [InlineData(20)] [InlineData(24)] [InlineData(27)]
    [InlineData(40)] [InlineData(45)]
    public async Task A_division_the_UI_enum_cannot_name_is_refused_at_the_facade_not_served(int divisional)
    {
        // These are engine-SUPPORTED divisions the UI schema cannot name. Before api#323's fix the facade accepted
        // them and the serialiser threw InvalidOperationException -> 500 on a division the capabilities endpoint
        // advertises. The refusal must be the facade's existing ValidationException (a 400), and it must happen
        // BEFORE a response record is built.
        await Assert.ThrowsAsync<ValidationException>(
            () => facade.GetChartsAsync(user, profileId, divisional, Token));
    }

    [Fact]
    public void A_division_outside_the_enum_is_refused_by_the_serialiser_not_snapped()
    {
        // Defence in depth: even bypassing the facade, the serialiser refuses rather than publishing a chart labelled
        // with a neighbour's division. This is the second line; the guard above is the reachable one.
        var ex = Assert.Throws<InvalidOperationException>(
            () => KundaliChartsSectionResponse.DivisionalName(16));
        Assert.Contains("16", ex.Message);
    }
}
