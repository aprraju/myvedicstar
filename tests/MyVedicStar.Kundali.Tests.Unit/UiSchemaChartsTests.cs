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
            .With<IKundaliBhavaRules>(new CalculationBhavaRules())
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
    [InlineData(1, "D1")] [InlineData(2, "D2")] [InlineData(3, "D3")] [InlineData(4, "D4")] [InlineData(7, "D7")]
    [InlineData(9, "D9")] [InlineData(10, "D10")] [InlineData(12, "D12")] [InlineData(16, "D16")]
    [InlineData(20, "D20")] [InlineData(24, "D24")] [InlineData(27, "D27")] [InlineData(30, "D30")]
    [InlineData(40, "D40")] [InlineData(45, "D45")] [InlineData(60, "D60")]
    public void Each_supported_division_maps_to_the_enum_string(int divisional, string expected)
    {
        Assert.Equal(expected, KundaliChartsSectionResponse.DivisionalName(divisional));
    }

    [Theory]
    [InlineData(4)] [InlineData(16)] [InlineData(20)] [InlineData(24)] [InlineData(27)]
    [InlineData(40)] [InlineData(45)]
    public async Task A_higher_varga_is_served_placed_and_parses(int divisional)
    {
        // These were refused (api#323) while the engine had no rule and the UI enum no name for them. Both now exist,
        // so the chart is placed by its BPHS ch. 6 rule and parses with the real UI schema.
        engine.Calculate(Arg.Any<KundaliEngineInput>()).Returns(new KundaliEngineResult(293.7857, 327.8196, 9, 10,
            null, null, null, Array.Empty<KundaliEngineGap>(), SiderealAscendantLongitude: 101.25));

        var section = await facade.GetChartsAsync(user, profileId, divisional, Token);
        var json = JsonSerializer.Serialize(KundaliChartsSectionResponse.From(section), ApiJson);

        UiContractConformanceTests.AssertUiSchemaAccepts(
            "kundali-charts.ts", "divisionalChartResponseSchema", json, $"charts-d{divisional}");
        Assert.Equal("validated", section.Precision.Status);
        Assert.Equal(2, section.Houses.Sum(house => house.Placements.Count));
        Assert.NotNull(section.AscendantSign);
    }

    [Fact]
    public async Task The_vargas_section_returns_all_sixteen_in_order_and_parses()
    {
        engine.Calculate(Arg.Any<KundaliEngineInput>()).Returns(new KundaliEngineResult(293.7857, 327.8196, 9, 10,
            null, null, null, Array.Empty<KundaliEngineGap>(), SiderealAscendantLongitude: 101.25));

        var section = await facade.GetVargasAsync(user, profileId, Token);
        var json = JsonSerializer.Serialize(KundaliVargasResponse.From(section), ApiJson);

        UiContractConformanceTests.AssertUiSchemaAccepts("kundali-vargas.ts", "kundaliVargasSchema", json, "vargas");
        Assert.Equal([1, 2, 3, 4, 7, 9, 10, 12, 16, 20, 24, 27, 30, 40, 45, 60],
            section.Vargas.Select(varga => varga.Divisional));

        // D60 keeps its provisional flag and has no Lagna (ADR-0016); every other varga is definitive with one.
        var d60 = section.Vargas.Single(varga => varga.Divisional == 60);
        Assert.Equal("provisional", d60.Precision.Status);
        Assert.Null(d60.AscendantSign);
        Assert.All(section.Vargas.Where(varga => varga.Divisional != 60), varga =>
        {
            Assert.Equal("validated", varga.Precision.Status);
            Assert.NotNull(varga.AscendantSign);
        });
    }

    [Fact]
    public async Task Each_varga_in_the_set_equals_the_single_chart_endpoint()
    {
        engine.Calculate(Arg.Any<KundaliEngineInput>()).Returns(new KundaliEngineResult(293.7857, 327.8196, 9, 10,
            null, null, null, Array.Empty<KundaliEngineGap>(), SiderealAscendantLongitude: 101.25));

        var set = await facade.GetVargasAsync(user, profileId, Token);
        foreach (var varga in set.Vargas)
        {
            var single = await facade.GetChartsAsync(user, profileId, varga.Divisional, Token);
            Assert.Equal(JsonSerializer.Serialize(KundaliChartsSectionResponse.From(single), ApiJson),
                JsonSerializer.Serialize(KundaliChartsSectionResponse.From(varga), ApiJson));
        }
    }

    [Theory]
    [InlineData(5)] [InlineData(8)] [InlineData(11)]
    public async Task A_division_outside_the_Shodashvarga_is_refused_at_the_facade(int divisional)
    {
        await Assert.ThrowsAsync<ValidationException>(
            () => facade.GetChartsAsync(user, profileId, divisional, Token));
    }

    [Fact]
    public void A_division_outside_the_enum_is_refused_by_the_serialiser_not_snapped()
    {
        // Defence in depth: even bypassing the facade, the serialiser refuses rather than publishing a chart labelled
        // with a neighbour's division. This is the second line; the guard above is the reachable one.
        var ex = Assert.Throws<InvalidOperationException>(
            () => KundaliChartsSectionResponse.DivisionalName(8));
        Assert.Contains("8", ex.Message);
    }

    private static KundaliEngineResult ChartWithGrahas(double? ascendant) => new(27.0, 100.0, 0, 3, null, null, null,
        Array.Empty<KundaliEngineGap>(),
        [
            new KundaliEngineGrahaPosition("Sun", 27.0, "Aries", null),
            new KundaliEngineGrahaPosition("Moon", 100.0, "Cancer", null),
            new KundaliEngineGrahaPosition("Mars", 200.0, "Libra", null),
            new KundaliEngineGrahaPosition("Mercury", 40.0, "Taurus", null),
            new KundaliEngineGrahaPosition("Jupiter", 130.0, "Leo", null),
            new KundaliEngineGrahaPosition("Venus", 355.0, "Pisces", null),
            new KundaliEngineGrahaPosition("Saturn", 250.0, "Sagittarius", null),
            new KundaliEngineGrahaPosition("Rahu", 300.0, "Aquarius", null),
            new KundaliEngineGrahaPosition("Ketu", 120.0, "Leo", null),
        ],
        ascendant);

    [Fact]
    public async Task The_bhavas_section_serialises_to_what_the_UI_schema_accepts()
    {
        engine.Calculate(Arg.Any<KundaliEngineInput>()).Returns(ChartWithGrahas(10.0));

        var section = await facade.GetBhavasAsync(user, profileId, Token);
        var json = JsonSerializer.Serialize(KundaliBhavasResponse.From(section), ApiJson);

        UiContractConformanceTests.AssertUiSchemaAccepts("kundali-bhavas.ts", "kundaliBhavasSchema", json, "bhavas");
        using var doc = JsonDocument.Parse(json);
        var root = doc.RootElement;
        Assert.Equal("computed", root.GetProperty("availability").GetString());
        Assert.Equal("equal-from-lagna", root.GetProperty("houseSystem").GetString());
        var first = root.GetProperty("bhavas")[0];
        Assert.Equal(355.0, first.GetProperty("startLongitude").GetDouble());
        Assert.Equal(10.0, first.GetProperty("midLongitude").GetDouble());
        Assert.Equal("Pisces", first.GetProperty("startSign").GetString());
        Assert.Contains("Venus", first.GetProperty("planets").EnumerateArray().Select(p => p.GetString()));
        var aspects = root.GetProperty("aspects");
        // The section schema scopes aspect validation so one bad row cannot blank the bhava table; the server is held
        // to the strict aspects schema here, so a value outside 0-60 virupas still fails this build.
        UiContractConformanceTests.AssertUiSchemaAccepts("kundali-bhavas.ts", "bhavaAspectsSchema",
            aspects.GetRawText(), "bhavas-aspects-strict");
        Assert.Equal(7, aspects.GetProperty("rows").GetArrayLength());
        Assert.Equal(["Rahu", "Ketu"], aspects.GetProperty("unsupported").EnumerateArray()
            .Select(gap => gap.GetProperty("planet").GetString()));
    }

    [Fact]
    public async Task Without_an_ascendant_the_bhavas_section_is_unsupported_and_parses()
    {
        engine.Calculate(Arg.Any<KundaliEngineInput>()).Returns(ChartWithGrahas(null));

        var json = JsonSerializer.Serialize(
            KundaliBhavasResponse.From(await facade.GetBhavasAsync(user, profileId, Token)), ApiJson);

        UiContractConformanceTests.AssertUiSchemaAccepts("kundali-bhavas.ts", "kundaliBhavasSchema", json,
            "bhavas-no-lagna");
        using var doc = JsonDocument.Parse(json);
        Assert.Equal("unsupported", doc.RootElement.GetProperty("availability").GetString());
        Assert.False(doc.RootElement.TryGetProperty("bhavas", out _));
    }
}
