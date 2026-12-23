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
/// The natal planets section and the divisional charts place every graha the engine published - not only the Sun and
/// Moon - with motion and combustion, and every payload still parses under the UI's own zod schemas.
/// </summary>
/// <remarks>
/// Before this change the facade read only the Sun/Moon port, so Mars..Ketu showed "Not available" in production even
/// though the engine published them through its reference gate. The engine result here is the real port shape with all
/// nine rows, and the dignity and divisional rules are the production ones.
/// </remarks>
public sealed class NatalGrahaSectionsTests
{
    private static readonly JsonSerializerOptions ApiJson = new() { PropertyNamingPolicy = JsonNamingPolicy.CamelCase };
    private static readonly CancellationToken Token = CancellationToken.None;

    private readonly ClaimsPrincipal user = new(new ClaimsIdentity([], "test"));
    private readonly Guid profileId = Guid.NewGuid();
    private readonly IKundaliProfileReader profiles = Substitute.For<IKundaliProfileReader>();
    private readonly IKundaliAstronomyMetadataReader metadata = Substitute.For<IKundaliAstronomyMetadataReader>();
    private readonly IKundaliCalculationEngine engine = Substitute.For<IKundaliCalculationEngine>();
    private readonly IKundaliFacade facade;

    // Sun at 100 (Cancer 10). Mercury 10 degrees away and direct (orb 14: combust). Venus 8 degrees away and retrograde
    // (orb 8: combust, on the boundary). Jupiter 11.5 degrees away (orb 11: not combust). Mars far away. Saturn at
    // 29.99999 Capricorn, which must not be printed as 30.0000. The nodes are opposite each other and regress.
    private const double Sun = 100.0;
    private const double Moon = 327.8196;
    private const double Mercury = 110.0;
    private const double Venus = 92.0;
    private const double Jupiter = 111.5;
    private const double Mars = 201.0;
    private const double Saturn = 299.99999;
    private const double Rahu = 45.25;
    private const double Ketu = 225.25;

    public NatalGrahaSectionsTests()
    {
        profiles.GetRegisteredAccountIdAsync(user, Token).Returns(Guid.NewGuid());
        profiles.GetDisplayAsync(user, profileId, Token).Returns(new KundaliProfileDisplay("Test",
            new DateOnly(1990, 4, 12), BirthTimeMode.Known, new TimeOnly(6, 15, 0), null, null, "Chennai", 13.0827m,
            80.2707m, "Asia/Kolkata"));
        metadata.GetAsync(user, Token).Returns(new KundaliAstronomyMetadata("analytical", "analytical", "Lahiri",
            "WholeSign", "Mean", "Sidereal"));
        engine.Calculate(Arg.Any<KundaliEngineInput>()).Returns(AllNine());

        facade = KundaliTestProvider.Create()
            .With(profiles)
            .With(Substitute.For<IKundaliRepository>())
            .With(Substitute.For<IKundaliAlertRepository>())
            .With(metadata)
            .With(engine)
            .With(Substitute.For<IKundaliResultCache>())
            .With<IKundaliDignityRules>(new CalculationDignityRules())
            .With<IKundaliDivisionalMapper>(new CalculationDivisionalMapper())
            .BuildFacade();
    }

    private static KundaliEngineResult AllNine(params string[] withheld)
    {
        var rows = new (string Graha, double Longitude, bool Retrograde)[]
        {
            ("Sun", Sun, false), ("Moon", Moon, false), ("Mars", Mars, false), ("Mercury", Mercury, false),
            ("Jupiter", Jupiter, false), ("Venus", Venus, true), ("Saturn", Saturn, false), ("Rahu", Rahu, true),
            ("Ketu", Ketu, true),
        };

        var positions = rows.Select(row => withheld.Contains(row.Graha)
                ? new KundaliEngineGrahaPosition(row.Graha, null, null, "No independent reference value is checked in.",
                    row.Retrograde)
                : new KundaliEngineGrahaPosition(row.Graha, row.Longitude,
                    KundaliSigns.NameOf((int)(row.Longitude / 30)), null, row.Retrograde))
            .ToArray();
        var gaps = withheld.Select(graha => new KundaliEngineGap($"GrahaPositions.{graha}",
            KundaliEngineReasons.UnvalidatedReference)).ToArray();

        return new KundaliEngineResult(Sun, Moon, 3, 10, null, null, null, gaps, positions);
    }

    [Fact]
    public async Task Every_published_graha_is_placed_and_the_rule_capabilities_say_so()
    {
        var section = await facade.GetPlanetsAsync(user, profileId, Token);

        Assert.Equal(NatalGrahaPlacements.All, section.Planets.Select(planet => planet.Planet));
        Assert.Equal(NatalGrahaPlacements.All, section.Rules.BodiesWithPositions);
        Assert.Empty(section.Rules.BodiesWithoutPositions);
        Assert.DoesNotContain(section.Unsupported, field => field.Path.StartsWith("Planets.", StringComparison.Ordinal));

        var mars = section.Planets.Single(planet => planet.Planet == "Mars");
        Assert.Equal("Libra", mars.Sign);
        Assert.Equal("Vishakha", mars.Nakshatra);
        Assert.Equal("Neutral", mars.Dignity);
        Assert.Null(mars.House);
    }

    [Fact]
    public async Task Motion_comes_from_the_engine_and_combustion_uses_the_classical_orbs()
    {
        var planets = (await facade.GetPlanetsAsync(user, profileId, Token)).Planets
            .ToDictionary(planet => planet.Planet, StringComparer.Ordinal);

        Assert.True(planets["Venus"].Retrograde);
        Assert.True(planets["Rahu"].Retrograde);
        Assert.False(planets["Mars"].Retrograde);

        Assert.True(planets["Mercury"].Combust);   // 10 deg, direct orb 14
        Assert.True(planets["Venus"].Combust);     // 8 deg, retrograde orb 8 (boundary is inclusive)
        Assert.False(planets["Jupiter"].Combust);  // 11.5 deg, orb 11
        Assert.False(planets["Mars"].Combust);
        Assert.False(planets["Sun"].Combust);      // the reference body is never combust
        Assert.False(planets["Rahu"].Combust);     // shadow points have no orb
        Assert.False(planets["Ketu"].Combust);
    }

    [Fact]
    public async Task Combustion_states_the_distance_from_the_sun_and_the_orb_it_was_judged_by()
    {
        var planets = (await facade.GetPlanetsAsync(user, profileId, Token)).Planets
            .ToDictionary(planet => planet.Planet, StringComparer.Ordinal);

        Assert.Equal(10.0, planets["Mercury"].SunDistance!.Value, 6);
        Assert.Equal(14.0, planets["Mercury"].CombustionOrb);   // direct Mercury
        Assert.Equal(8.0, planets["Venus"].CombustionOrb);      // retrograde Venus
        Assert.Null(planets["Sun"].SunDistance);
        Assert.Null(planets["Sun"].CombustionOrb);
        Assert.Null(planets["Rahu"].CombustionOrb);
        Assert.NotNull(planets["Rahu"].SunDistance);
    }

    [Fact]
    public async Task A_mercury_early_in_the_next_sign_is_still_combust_by_distance_not_by_sign()
    {
        // Sun at Capricorn 24.3, Mercury at Aquarius 0.9: different signs, 6.6 degrees apart, within the direct orb.
        var result = AllNine();
        var rows = result.GrahaPositions!.Select(row => row.Graha switch
        {
            "Sun" => row with { SiderealLongitude = 294.3 },
            "Mercury" => row with { SiderealLongitude = 300.9, Retrograde = false },
            _ => row
        }).ToArray();
        engine.Calculate(Arg.Any<KundaliEngineInput>()).Returns(result with { SiderealSunLongitude = 294.3, GrahaPositions = rows });

        var mercury = (await facade.GetPlanetsAsync(user, profileId, Token)).Planets.Single(p => p.Planet == "Mercury");

        Assert.True(mercury.Combust);
        Assert.Equal(6.6, mercury.SunDistance!.Value, 6);
        Assert.Equal(14.0, mercury.CombustionOrb);
    }

    [Fact]
    public async Task Every_graha_aspects_its_seventh_sign_and_names_who_aspects_and_joins_it()
    {
        var planets = (await facade.GetPlanetsAsync(user, profileId, Token)).Planets
            .ToDictionary(planet => planet.Planet, StringComparer.Ordinal);

        // The Sun in Cancer aspects Capricorn even though no graha but Saturn sits there; Saturn's 7th falls back on it.
        Assert.Equal(["Capricorn"], planets["Sun"].AspectedSigns);
        Assert.Equal(["Saturn"], planets["Sun"].AspectedBy);
        Assert.Equal(["Mercury", "Jupiter", "Venus"], planets["Sun"].Conjunctions);
        // Special aspects, in house order from the graha: Jupiter 5/7/9, Saturn 3/7/10, Mars 4/7/8.
        Assert.Equal(["Scorpio", "Capricorn", "Pisces"], planets["Jupiter"].AspectedSigns);
        Assert.Equal(["Pisces", "Cancer", "Libra"], planets["Saturn"].AspectedSigns);
        Assert.Equal(["Capricorn", "Aries", "Taurus"], planets["Mars"].AspectedSigns);
        // The nodes: 7th only.
        Assert.Equal(["Scorpio"], planets["Rahu"].AspectedSigns);
        // Rahu in Taurus receives Ketu's 7th and the 8th-house special aspect of Mars in Libra.
        Assert.Equal(["Mars", "Ketu"], planets["Rahu"].AspectedBy);
    }

    [Fact]
    public async Task The_sign_lord_relationship_is_natural_temporal_and_compound()
    {
        var planets = (await facade.GetPlanetsAsync(user, profileId, Token)).Planets
            .ToDictionary(planet => planet.Planet, StringComparer.Ordinal);

        // Sun in Cancer: the Moon is its natural friend; the Moon in Aquarius is 8th from Cancer, a temporal enemy.
        Assert.Equal(new KundaliSignLordRelation("friend", "enemy", "neutral"), planets["Sun"].SignLordRelation);
        // Moon in Aquarius: Saturn is neutral to it by nature; Saturn in Capricorn is 12th, a temporal friend.
        Assert.Equal(new KundaliSignLordRelation("neutral", "friend", "friend"), planets["Moon"].SignLordRelation);
        // Saturn in its own Capricorn, and the nodes, have none.
        Assert.Null(planets["Saturn"].SignLordRelation);
        Assert.Null(planets["Rahu"].SignLordRelation);
    }

    [Fact]
    public async Task A_retrograde_venus_nine_degrees_from_the_sun_is_outside_its_narrower_orb()
    {
        // Retrograde Venus has the reduced 8 degree orb, so 9 degrees is not combust (a direct Venus would be, at 10).
        var result = AllNine();
        var rows = result.GrahaPositions!.Select(row => row.Graha == "Venus"
            ? row with { SiderealLongitude = Sun - 9, Retrograde = true }
            : row).ToArray();
        engine.Calculate(Arg.Any<KundaliEngineInput>()).Returns(result with { GrahaPositions = rows });

        var venus = (await facade.GetPlanetsAsync(user, profileId, Token)).Planets.Single(p => p.Planet == "Venus");

        Assert.False(venus.Combust);
    }

    [Fact]
    public async Task A_graha_the_gate_withheld_stays_withheld_with_the_engines_reason()
    {
        engine.Calculate(Arg.Any<KundaliEngineInput>()).Returns(AllNine("Saturn", "Rahu"));

        var section = await facade.GetPlanetsAsync(user, profileId, Token);

        Assert.Equal(new[] { "Saturn", "Rahu" }, section.Rules.BodiesWithoutPositions);
        Assert.DoesNotContain(section.Planets, planet => planet.Planet is "Saturn" or "Rahu");
        Assert.Equal(KundaliUnsupportedReasons.UnvalidatedReference,
            section.Unsupported.Single(field => field.Path == "Planets.Saturn").Reason);
    }

    [Fact]
    public async Task An_inexact_birth_time_names_the_birth_time_for_the_seven_grahas_the_engine_withheld_for_it()
    {
        engine.Calculate(Arg.Any<KundaliEngineInput>()).Returns(new KundaliEngineResult(null, null, null, null, null,
            null, null, [new KundaliEngineGap("GrahaPositions", KundaliEngineReasons.RequiresExactBirthTime)]));

        var section = await facade.GetPlanetsAsync(user, profileId, Token);

        Assert.Empty(section.Planets);
        Assert.Equal(KundaliUnsupportedReasons.RequiresExactBirthTime,
            section.Unsupported.Single(field => field.Path == "Planets.Mars").Reason);
    }

    [Fact]
    public async Task Planets_with_all_nine_positions_parse_under_the_UI_schema()
    {
        var section = await facade.GetPlanetsAsync(user, profileId, Token);
        var json = JsonSerializer.Serialize(KundaliPlanetsSectionResponse.From(section), ApiJson);

        UiContractConformanceTests.AssertUiSchemaAccepts(
            "kundali-planets.ts", "kundaliPlanetsSchema", json, "planets-all-nine");

        using var document = JsonDocument.Parse(json);
        var planets = document.RootElement.GetProperty("planets").EnumerateArray()
            .ToDictionary(planet => planet.GetProperty("planet").GetString()!);
        Assert.Equal(9, planets.Count);
        Assert.True(planets["mercury"].GetProperty("combust").GetBoolean());
        Assert.True(planets["venus"].GetProperty("retrograde").GetBoolean());
        Assert.True(planets["saturn"].GetProperty("degreeInSign").GetDecimal() < 30m);
        // Rahu and Ketu are always opposite, so each casts its 7th-sign aspect on the other.
        Assert.Contains(planets["rahu"].GetProperty("aspects").EnumerateArray(),
            aspect => aspect.GetProperty("to").GetString() == "ketu");
        // Motion and combustion are now known, so they are no longer listed as unsupported for a placed graha.
        Assert.DoesNotContain(planets["mars"].GetProperty("unsupported").EnumerateArray(),
            entry => entry.GetProperty("path").GetString()!.EndsWith("/retrograde", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Planets_with_withheld_grahas_parse_under_the_UI_schema()
    {
        engine.Calculate(Arg.Any<KundaliEngineInput>()).Returns(AllNine("Saturn", "Rahu", "Ketu"));

        var section = await facade.GetPlanetsAsync(user, profileId, Token);
        var json = JsonSerializer.Serialize(KundaliPlanetsSectionResponse.From(section), ApiJson);

        UiContractConformanceTests.AssertUiSchemaAccepts(
            "kundali-planets.ts", "kundaliPlanetsSchema", json, "planets-six-placed");
        using var document = JsonDocument.Parse(json);
        Assert.Equal(9, document.RootElement.GetProperty("planets").GetArrayLength());
    }

    [Theory]
    [InlineData(1)] [InlineData(2)] [InlineData(3)] [InlineData(7)] [InlineData(9)] [InlineData(10)]
    [InlineData(12)] [InlineData(30)]
    public async Task Every_divisional_chart_places_all_nine_and_parses_under_the_UI_schema(int divisional)
    {
        var section = await facade.GetChartsAsync(user, profileId, divisional, Token);

        var placed = section.Houses.SelectMany(house => house.Placements).ToArray();
        Assert.Equal(NatalGrahaPlacements.All.OrderBy(name => name), placed.Select(p => p.Planet).OrderBy(name => name));
        Assert.All(placed, placement => Assert.InRange(placement.DegreeWithinSign, 0m, 29.9999m));

        var json = JsonSerializer.Serialize(KundaliChartsSectionResponse.From(section), ApiJson);
        UiContractConformanceTests.AssertUiSchemaAccepts(
            "kundali-charts.ts", "divisionalChartResponseSchema", json, $"charts-d{divisional}-all-nine");
    }

    [Fact]
    public async Task The_provisional_d60_places_all_nine_but_is_never_presented_as_definitive()
    {
        // D60 used to be an unplaced chart because no Shashtiamsa rule existed. The BPHS rule is now implemented, so the
        // grahas are placed - but the capability boundary keeps D60 provisional, and the precision says so.
        var section = await facade.GetChartsAsync(user, profileId, 60, Token);

        var placed = section.Houses.SelectMany(house => house.Placements).ToArray();
        Assert.Equal(NatalGrahaPlacements.All.OrderBy(name => name), placed.Select(p => p.Planet).OrderBy(name => name));
        Assert.Equal("provisional", section.Precision.Status);
        Assert.Equal(KundaliUnsupportedReasons.ProvisionalDivisional, section.Precision.Reason);

        // Mars at Libra 21 deg: 42 half-degree parts, 42 mod 12 = 6, the 7th sign from Libra: Aries.
        Assert.Equal("Aries", placed.Single(p => p.Planet == "Mars").Sign);

        var json = JsonSerializer.Serialize(KundaliChartsSectionResponse.From(section), ApiJson);
        UiContractConformanceTests.AssertUiSchemaAccepts(
            "kundali-charts.ts", "divisionalChartResponseSchema", json, "charts-d60-provisional");
        using var document = JsonDocument.Parse(json);
        var precision = document.RootElement.GetProperty("precision");
        Assert.Equal("approximate", precision.GetProperty("status").GetString());
        Assert.Equal("provisional-divisional", precision.GetProperty("reason").GetString());
        // No Lagna marker on D60: a half-degree cut needs an arc-second Lagna the provider set does not reach.
        Assert.False(document.RootElement.TryGetProperty("ascendantSign", out _));
    }

    [Theory]
    [InlineData(1, "Aries")]    // Lagna at Aries 15 deg
    [InlineData(9, "Leo")]      // Aries is movable: navamsas from Aries; 15 / 3.333 -> the 5th -> Leo
    [InlineData(3, "Leo")]      // second drekkana: the 5th from Aries
    [InlineData(12, "Libra")]   // 15 / 2.5 -> the 7th dwadasamsa from Aries
    public async Task The_published_ascendant_marks_the_lagna_sign_of_each_divisional(int divisional, string expected)
    {
        engine.Calculate(Arg.Any<KundaliEngineInput>()).Returns(AllNine() with { SiderealAscendantLongitude = 15.0 });

        var section = await facade.GetChartsAsync(user, profileId, divisional, Token);
        Assert.Equal(expected, section.AscendantSign);

        var json = JsonSerializer.Serialize(KundaliChartsSectionResponse.From(section), ApiJson);
        UiContractConformanceTests.AssertUiSchemaAccepts(
            "kundali-charts.ts", "divisionalChartResponseSchema", json, $"charts-d{divisional}-with-lagna");
        using var document = JsonDocument.Parse(json);
        Assert.Equal(expected, document.RootElement.GetProperty("ascendantSign").GetString());
        // The Lagna names one of the houses the chart publishes, so a client can always find it.
        Assert.Contains(document.RootElement.GetProperty("houses").EnumerateArray(),
            house => house.GetProperty("sign").GetString() == expected);
    }

    [Fact]
    public async Task A_withheld_ascendant_leaves_the_chart_without_a_lagna_marker()
    {
        // AllNine() carries no ascendant: the engine withheld it. Nothing is guessed in its place.
        var section = await facade.GetChartsAsync(user, profileId, 1, Token);

        Assert.Null(section.AscendantSign);
        var json = JsonSerializer.Serialize(KundaliChartsSectionResponse.From(section), ApiJson);
        using var document = JsonDocument.Parse(json);
        Assert.False(document.RootElement.TryGetProperty("ascendantSign", out _));
    }

    [Fact]
    public async Task The_d9_places_each_graha_in_its_navamsa_sign()
    {
        var section = await facade.GetChartsAsync(user, profileId, 9, Token);
        var signOf = section.Houses.SelectMany(house => house.Placements)
            .ToDictionary(placement => placement.Planet, placement => placement.Sign);

        // Mars at Libra 21: Libra's navamsas start from Libra, 21/3.333 -> the 7th pada -> Aries.
        Assert.Equal("Aries", signOf["Mars"]);
        // Rahu at Taurus 15.25: Taurus starts from Capricorn, 15.25/3.333 -> the 5th -> Taurus.
        Assert.Equal("Taurus", signOf["Rahu"]);
    }

    [Fact]
    public async Task A_withheld_graha_is_absent_from_the_chart_rather_than_guessed()
    {
        engine.Calculate(Arg.Any<KundaliEngineInput>()).Returns(AllNine("Saturn"));

        var section = await facade.GetChartsAsync(user, profileId, 1, Token);

        var placed = section.Houses.SelectMany(house => house.Placements).Select(p => p.Planet).ToArray();
        Assert.Equal(8, placed.Length);
        Assert.DoesNotContain("Saturn", placed);
    }
}
