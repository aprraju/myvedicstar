using System.Security.Claims;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using MyVedicStar.API.Contracts;
using MyVedicStar.Kundali.Business;
using MyVedicStar.Kundali.Shared;
using MyVedicStar.VedicProfiles.Shared;
using NSubstitute;
using Xunit;

namespace MyVedicStar.Kundali.Tests.Unit;

/// <summary>
/// api#322: the planets section, built by the REAL facade, serialises to a payload the UI schema accepts.
/// </summary>
/// <remarks>
/// A schema guard needs a real response record. The facade harness is the same one KundaliUnsupportedReasonTests
/// uses (engine produces nothing, which is the state where planets are withheld) - so the payload exercised here is
/// the withheld shape the UI actually receives, not a hand-built one.
/// </remarks>
public sealed class UiSchemaPlanetsTests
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
    private readonly IKundaliCalculationEngine engine;
    private readonly IKundaliFacade facade;
    private static readonly CancellationToken Token = CancellationToken.None;

    public UiSchemaPlanetsTests()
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
            .With(profiles)
            .With(repository)
            .With(alerts)
            .With(metadata)
            .With(engine)
            .With(Substitute.For<IKundaliResultCache>())
            // The real rules, so a placed graha's dignity, aspects and divisional sign are what production computes.
            .With<IKundaliDignityRules>(new CalculationDignityRules())
            .With<IKundaliDivisionalMapper>(new CalculationDivisionalMapper())
            .BuildFacade();
    }

    [Fact]
    public async Task Planets_section_serialises_to_what_the_UI_schema_accepts()
    {
        var section = await facade.GetPlanetsAsync(user, profileId, Token);
        var json = JsonSerializer.Serialize(KundaliPlanetsSectionResponse.From(section), ApiJson);

        UiContractConformanceTests.AssertUiSchemaAccepts(
            "kundali-planets.ts", "kundaliPlanetsSchema", json, "planets-withheld");
    }

    [Fact]
    public async Task Planets_with_real_positions_serialise_to_what_the_UI_schema_accepts()
    {
        // The production shape that failed to parse: Sun in Capricorn, Moon in Aquarius, the other seven withheld.
        // The withheld-only test above never produced a planet row, so it could not see the casing, null and aspect
        // mismatches.
        engine.Calculate(Arg.Any<KundaliEngineInput>()).Returns(new KundaliEngineResult(293.7857, 327.8196, 9, 10,
            null, null, null, Array.Empty<KundaliEngineGap>()));

        var section = await facade.GetPlanetsAsync(user, profileId, Token);
        var json = JsonSerializer.Serialize(KundaliPlanetsSectionResponse.From(section), ApiJson);

        UiContractConformanceTests.AssertUiSchemaAccepts(
            "kundali-planets.ts", "kundaliPlanetsSchema", json, "planets-placed");
        using var document = JsonDocument.Parse(json);
        var planets = document.RootElement.GetProperty("planets").EnumerateArray().ToArray();
        Assert.Equal(9, planets.Length);
        var sun = planets.Single(planet => planet.GetProperty("planet").GetString() == "sun");
        Assert.Equal("enemy", sun.GetProperty("dignity").GetString());
        // 293.79 deg sidereal: Dhanishta spans 293°20' to 306°40', so this is its first pada.
        Assert.Equal("Dhanishta", sun.GetProperty("nakshatra").GetString());
        Assert.Equal(1, sun.GetProperty("pada").GetInt32());
        Assert.False(sun.TryGetProperty("house", out _));
        var mars = planets.Single(planet => planet.GetProperty("planet").GetString() == "mars");
        Assert.False(mars.TryGetProperty("sign", out _));
        Assert.Equal("planets/mars", mars.GetProperty("unsupported")[0].GetProperty("path").GetString());
    }

    [Fact]
    public async Task An_aspect_names_the_graha_in_the_aspected_sign()
    {
        // Sun in Capricorn and Moon in Cancer: each casts its 7th-house aspect onto the other's sign.
        engine.Calculate(Arg.Any<KundaliEngineInput>()).Returns(new KundaliEngineResult(285.0, 105.0, 9, 3,
            null, null, null, Array.Empty<KundaliEngineGap>()));

        var section = await facade.GetPlanetsAsync(user, profileId, Token);
        var json = JsonSerializer.Serialize(KundaliPlanetsSectionResponse.From(section), ApiJson);

        UiContractConformanceTests.AssertUiSchemaAccepts(
            "kundali-planets.ts", "kundaliPlanetsSchema", json, "planets-aspect");
        using var document = JsonDocument.Parse(json);
        var sun = document.RootElement.GetProperty("planets").EnumerateArray()
            .Single(planet => planet.GetProperty("planet").GetString() == "sun");
        var aspect = Assert.Single(sun.GetProperty("aspects").EnumerateArray().ToArray());
        Assert.Equal("moon", aspect.GetProperty("to").GetString());
        Assert.Equal("full", aspect.GetProperty("type").GetString());
    }

    [Fact]
    public async Task Rows_carry_their_lords_lordships_and_aspected_houses_and_the_Lagna_row()
    {
        // Synthetic chart: Lagna Cancer 11° (Pushya pada 3), Sun Capricorn 15° (Shravana), Moon Cancer 15° (Pushya).
        engine.Calculate(Arg.Any<KundaliEngineInput>()).Returns(new KundaliEngineResult(285.0, 105.0, 9, 3,
            null, null, null, Array.Empty<KundaliEngineGap>(), SiderealAscendantLongitude: 101.0));

        var section = await facade.GetPlanetsAsync(user, profileId, Token);
        var json = JsonSerializer.Serialize(KundaliPlanetsSectionResponse.From(section), ApiJson);

        UiContractConformanceTests.AssertUiSchemaAccepts(
            "kundali-planets.ts", "kundaliPlanetsSchema", json, "planets-lords");
        using var document = JsonDocument.Parse(json);
        var lagna = document.RootElement.GetProperty("ascendant");
        Assert.Equal("Cancer", lagna.GetProperty("sign").GetString());
        Assert.Equal("Pushya", lagna.GetProperty("nakshatra").GetString());
        Assert.Equal(3, lagna.GetProperty("pada").GetInt32());
        Assert.Equal("moon", lagna.GetProperty("signLord").GetString());
        Assert.Equal("saturn", lagna.GetProperty("nakshatraLord").GetString());

        var planets = document.RootElement.GetProperty("planets").EnumerateArray().ToArray();
        var sun = planets.Single(planet => planet.GetProperty("planet").GetString() == "sun");
        Assert.Equal("saturn", sun.GetProperty("signLord").GetString());
        Assert.Equal("moon", sun.GetProperty("nakshatraLord").GetString());
        // Leo is the 2nd from a Cancer Lagna; the Sun's 7th aspect from Capricorn falls on Cancer, the 1st.
        Assert.Equal([2], sun.GetProperty("lordOfHouses").EnumerateArray().Select(house => house.GetInt32()));
        Assert.Equal([1], sun.GetProperty("aspectedHouses").EnumerateArray().Select(house => house.GetInt32()));
        var moon = planets.Single(planet => planet.GetProperty("planet").GetString() == "moon");
        Assert.Equal([1], moon.GetProperty("lordOfHouses").EnumerateArray().Select(house => house.GetInt32()));
        Assert.Equal([7], moon.GetProperty("aspectedHouses").EnumerateArray().Select(house => house.GetInt32()));
    }

    [Theory]
    [InlineData(0, "Ketu")] // Ashwini
    [InlineData(9, "Ketu")] // Magha
    [InlineData(18, "Ketu")] // Mula
    [InlineData(3, "Moon")] // Rohini
    [InlineData(26, "Mercury")] // Revati
    public void Nakshatra_lords_follow_the_Vimshottari_sequence(int nakshatra, string lord) =>
        Assert.Equal(lord, KundaliLordships.NakshatraLord(nakshatra));

    [Fact]
    public void Nodes_lord_no_house()
    {
        Assert.Empty(KundaliLordships.HousesLordedBy("Rahu", 0));
        // Aries Lagna: Mars lords the 1st and 8th.
        Assert.Equal([1, 8], KundaliLordships.HousesLordedBy("Mars", 0));
    }

    // api#322 (recorded on the issue, not fixed here): GET /sections/charts cannot parse in the UI today.
    // KundaliChartsSectionResponse.Divisional is an int while the UI enum divisionalChartValues is a closed
    // string set (D1|D2|...|BhavaChalit), so safeParse fails with invalid_value at path divisional. That is a
    // contract-shape defect, not a guard, and needs its own change.

    // Bala and Remedies guards are left to #322 too: the harness has no IKundaliShadbalaRules /
    // IKundaliYogaRules registered, so the facade throws before a response exists. That is test setup,
    // not a contract problem - the withheld shape is reachable once those stubs are supplied.
}
