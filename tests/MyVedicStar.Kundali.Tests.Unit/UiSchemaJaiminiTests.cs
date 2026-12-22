using System.Security.Claims;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using MyVedicStar.API.Contracts;
using MyVedicStar.Astronomy.Calculation;
using MyVedicStar.Kundali.Business;
using MyVedicStar.Kundali.Calculation;
using MyVedicStar.Kundali.Shared;
using MyVedicStar.VedicProfiles.Shared;
using NSubstitute;
using Xunit;

namespace MyVedicStar.Kundali.Tests.Unit;

/// <summary>
/// The Jaimini and upagraha sections through the real systems facade and the real section builder, serialised and run
/// through the UI's zod schemas, computed and withheld.
/// </summary>
public sealed class UiSchemaJaiminiTests
{
    private static readonly JsonSerializerOptions ApiJson = new() { PropertyNamingPolicy = JsonNamingPolicy.CamelCase };
    private static readonly CancellationToken Token = CancellationToken.None;
    private static readonly ServiceProvider Astronomy = new ServiceCollection().AddAstronomy().BuildServiceProvider();

    private readonly ClaimsPrincipal user = new(new ClaimsIdentity([], "test"));
    private readonly Guid profileId = Guid.NewGuid();

    // Synthetic positions (not a real chart).
    private static readonly (string Graha, double Longitude)[] Synthetic =
    [
        ("Sun", 263.4), ("Moon", 5.6), ("Mars", 200.1), ("Mercury", 250.2), ("Jupiter", 95.5), ("Venus", 290.7),
        ("Saturn", 300.3), ("Rahu", 33.3), ("Ketu", 213.3),
    ];

    private IKundaliSystemsFacade Facade(BirthTimeMode mode, double? ascendant, bool allGrahas = true)
    {
        var profiles = Substitute.For<IKundaliProfileReader>();
        profiles.GetDisplayAsync(user, profileId, Token).Returns(new KundaliProfileDisplay("Synthetic",
            new DateOnly(2001, 1, 4), mode, mode == BirthTimeMode.Known ? new TimeOnly(9, 30) : null, null, null,
            "Synthetic", 17.385m, 78.4867m, "Asia/Kolkata"));
        var metadata = Substitute.For<IKundaliAstronomyMetadataReader>();
        metadata.GetAsync(user, Token).Returns(new KundaliAstronomyMetadata("analytical", "analytical", "Lahiri",
            "WholeSign", "Mean", "Sidereal"));
        var engine = Substitute.For<IKundaliCalculationEngine>();
        engine.Calculate(Arg.Any<KundaliEngineInput>()).Returns(new KundaliEngineResult(263.4, 5.6, 8, 0, null, null,
            null, [], Synthetic.Skip(allGrahas ? 0 : 1)
                .Select(g => new KundaliEngineGrahaPosition(g.Graha, g.Longitude, "x", null, false)).ToArray(),
            ascendant));

        return KundaliTestProvider.Create().With(profiles).With(metadata).With(engine)
            .With(Substitute.For<IKundaliRepository>()).With(Substitute.For<IKundaliAlertRepository>())
            .With(Substitute.For<IKundaliResultCache>())
            .With<IKundaliSpecialPointsRules>(new BuilderRules())
            .Build().CreateScope().ServiceProvider.GetRequiredService<IKundaliSystemsFacade>();
    }

    [Fact]
    public async Task A_computed_jaimini_section_parses_and_places_the_karakamsa_first()
    {
        var section = await Facade(BirthTimeMode.Known, 250.0).GetJaiminiAsync(user, profileId, null, Token);
        var json = JsonSerializer.Serialize(KundaliJaiminiResponse.From(section), ApiJson);

        UiContractConformanceTests.AssertUiSchemaAccepts("kundali-jaimini.ts", "kundaliJaiminiSchema", json,
            "jaimini-computed");
        using var document = JsonDocument.Parse(json);
        var root = document.RootElement;
        // Atmakaraka: the Sun at 23.4° Sagittarius; its navamsa (the 8th from Aries for a fire sign) is Scorpio.
        Assert.Equal("bphs-7", root.GetProperty("karakaScheme").GetString());
        Assert.Equal("sun", root.GetProperty("atmakaraka").GetProperty("planet").GetString());
        Assert.Equal("Scorpio", root.GetProperty("karakamsaSign").GetString());
        Assert.Equal("Scorpio", root.GetProperty("swamsaChart").GetProperty("ascendantSign").GetString());
        Assert.Equal("Sagittarius", root.GetProperty("arudhaChart").GetProperty("ascendantSign").GetString());
    }

    [Theory]
    [InlineData(BirthTimeMode.Unknown, 250.0, true, "birth-time-unknown")]
    [InlineData(BirthTimeMode.Known, null, true, "unvalidated-reference")]
    [InlineData(BirthTimeMode.Known, 250.0, false, "unvalidated-reference")]
    public async Task A_withheld_jaimini_section_states_why(BirthTimeMode mode, double? ascendant, bool all,
        string reason)
    {
        var section = await Facade(mode, ascendant, all).GetJaiminiAsync(user, profileId, "bphs-8", Token);
        var json = JsonSerializer.Serialize(KundaliJaiminiResponse.From(section), ApiJson);

        UiContractConformanceTests.AssertUiSchemaAccepts("kundali-jaimini.ts", "kundaliJaiminiSchema", json,
            "jaimini-withheld");
        Assert.Contains($"\"reason\":\"{reason}\"", json, StringComparison.Ordinal);
    }

    [Fact]
    public async Task The_eight_karaka_scheme_is_honoured_and_an_unknown_scheme_refused()
    {
        var facade = Facade(BirthTimeMode.Known, 250.0);
        var eight = await facade.GetJaiminiAsync(user, profileId, " BPHS-8 ", Token);
        // Rahu at 3.3° Taurus counts 26.7°, beating the Sun's 23.4° Sagittarius.
        Assert.Equal(("bphs-8", "Rahu"), (eight.KarakaScheme, eight.Atmakaraka!.Planet));
        UiContractConformanceTests.AssertUiSchemaAccepts("kundali-jaimini.ts", "kundaliJaiminiSchema",
            JsonSerializer.Serialize(KundaliJaiminiResponse.From(eight), ApiJson), "jaimini-eight");

        await Assert.ThrowsAsync<MyVedicStar.Shared.Exceptions.ValidationException>(() =>
            facade.GetJaiminiAsync(user, profileId, "jaimini-9", Token));
    }

    [Fact]
    public async Task Upagrahas_parse_with_all_seven_and_the_chart_includes_them()
    {
        var section = await Facade(BirthTimeMode.Known, 250.0).GetUpagrahasAsync(user, profileId, Token);
        var json = JsonSerializer.Serialize(KundaliUpagrahasResponse.From(section), ApiJson);

        UiContractConformanceTests.AssertUiSchemaAccepts("kundali-jaimini.ts", "kundaliUpagrahasSchema", json, "upagrahas-computed");
        using var document = JsonDocument.Parse(json);
        Assert.Equal(7, document.RootElement.GetProperty("upagrahas").GetArrayLength());
        var placed = document.RootElement.GetProperty("chart").GetProperty("houses").EnumerateArray()
            .SelectMany(house => house.GetProperty("placements").EnumerateArray())
            .Select(placement => placement.GetProperty("planet").GetString())
            .ToArray();
        Assert.Contains("Dhuma", placed);
        Assert.Contains("Gulika", placed);
        Assert.Contains("Sun", placed);
        Assert.Equal(16, placed.Length);
    }

    [Fact]
    public async Task Without_a_published_ascendant_gulika_and_mandi_are_withheld_with_the_reason()
    {
        // The facade still serves the five Sun-based points; the builder's gate (here: a latitude outside an empty
        // reference set) withholds the time-based pair.
        var rules = new BuilderRules(AscendantValidation.None);
        var section = rules.Upagrahas(new KundaliEngineInput(new DateOnly(2001, 1, 4), BirthTimeMode.Known,
                new TimeOnly(9, 30), 17.385m, 78.4867m, "Asia/Kolkata", "Lahiri"),
            Synthetic.Select(g => new KundaliEngineGrahaPosition(g.Graha, g.Longitude, "x", null)).ToArray(), null);
        var json = JsonSerializer.Serialize(KundaliUpagrahasResponse.From(section), ApiJson);

        UiContractConformanceTests.AssertUiSchemaAccepts("kundali-jaimini.ts", "kundaliUpagrahasSchema", json,
            "upagrahas-five");
        Assert.Equal(5, section.Upagrahas.Count);
        Assert.Equal(KundaliCalculationReasons.UnvalidatedReference, section.TimeBasedReason);
    }

    /// <summary>The production section builder behind the port (the Integration adapter only converts types).</summary>
    private sealed class BuilderRules(AscendantValidation? gate = null) : IKundaliSpecialPointsRules
    {
        private SpecialPointsSectionBuilder Builder => new(Astronomy.GetRequiredService<IAyanamsa>(),
            Astronomy.GetRequiredService<ISunEventCalculator>(),
            gate ?? AscendantCalculator.Validate(AscendantTests.CheckedInReferences()));

        private static Dictionary<string, double> Longitudes(IReadOnlyList<KundaliEngineGrahaPosition> grahas) =>
            grahas.ToDictionary(g => g.Graha, g => g.SiderealLongitude!.Value, StringComparer.Ordinal);

        public IReadOnlyList<string> KarakaSchemes => SpecialPointsSectionBuilder.KarakaSchemes;

        public KundaliJaiminiSection Jaimini(IReadOnlyList<KundaliEngineGrahaPosition> grahas, double ascendant,
            string karakaScheme) =>
            Builder.Jaimini(Longitudes(grahas), ascendant, karakaScheme);

        public KundaliUpagrahasSection Upagrahas(KundaliEngineInput birth,
            IReadOnlyList<KundaliEngineGrahaPosition> grahas, double? ascendant) =>
            Builder.Upagrahas(new KundaliCalculationRequest(birth.BirthDate, birth.BirthTimeMode, birth.BirthTime,
                birth.Latitude, birth.Longitude, birth.TimezoneId, birth.Ayanamsa), Longitudes(grahas), ascendant);
    }
}
