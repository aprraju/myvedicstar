using System.Security.Claims;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using MyVedicStar.API.Contracts;
using MyVedicStar.Astronomy.Calculation;
using MyVedicStar.Kundali.Business;
using MyVedicStar.Kundali.Calculation;
using MyVedicStar.Kundali.Shared;
using MyVedicStar.Shared.Exceptions;
using MyVedicStar.VedicProfiles.Shared;
using NSubstitute;
using Xunit;

namespace MyVedicStar.Kundali.Tests.Unit;

/// <summary>
/// The KP section through the real systems facade, serialised and run through the UI's zod schema: the withheld shape
/// (inexact birth time, unpublished ascendant) and a computed chart cast by the real KP engine.
/// </summary>
public sealed class UiSchemaKpTests
{
    private static readonly JsonSerializerOptions ApiJson = new() { PropertyNamingPolicy = JsonNamingPolicy.CamelCase };
    private static readonly CancellationToken Token = CancellationToken.None;

    private readonly ClaimsPrincipal user = new(new ClaimsIdentity([], "test"));
    private readonly Guid profileId = Guid.NewGuid();
    private readonly IKundaliProfileReader profiles = Substitute.For<IKundaliProfileReader>();
    private readonly IKundaliCalculationEngine engine = Substitute.For<IKundaliCalculationEngine>();
    private readonly CalculationKpRules rules = new();

    private static readonly (string Graha, double Longitude)[] Synthetic =
    [
        ("Sun", 123.4), ("Moon", 5.6), ("Mars", 200.1), ("Mercury", 140.2), ("Jupiter", 95.5), ("Venus", 160.7),
        ("Saturn", 300.3), ("Rahu", 33.3), ("Ketu", 213.3),
    ];

    private IKundaliSystemsFacade Facade(BirthTimeMode mode, double? ascendant)
    {
        profiles.GetRegisteredAccountIdAsync(user, Token).Returns(Guid.NewGuid());
        profiles.GetDisplayAsync(user, profileId, Token).Returns(new KundaliProfileDisplay("Synthetic",
            new DateOnly(2001, 3, 4), mode, mode == BirthTimeMode.Known ? new TimeOnly(9, 30) : null, null, null,
            "Synthetic", 17.385m, 78.4867m, "Asia/Kolkata"));
        var metadata = Substitute.For<IKundaliAstronomyMetadataReader>();
        metadata.GetAsync(user, Token).Returns(new KundaliAstronomyMetadata("analytical", "analytical", "Lahiri",
            "WholeSign", "Mean", "Sidereal"));
        engine.Calculate(Arg.Any<KundaliEngineInput>()).Returns(new KundaliEngineResult(123.4, 5.6, 4, 0, null, null,
            null, [], Synthetic.Select(g => new KundaliEngineGrahaPosition(g.Graha, g.Longitude, "x", null,
                g.Graha is "Rahu" or "Ketu")).ToArray(), ascendant));

        // The main facade shares the container, so its own ports are satisfied with inert substitutes.
        return KundaliTestProvider.Create().With(profiles).With(metadata).With(engine)
            .With(Substitute.For<IKundaliRepository>()).With(Substitute.For<IKundaliAlertRepository>())
            .With(Substitute.For<IKundaliResultCache>())
            .With<IKundaliKpRules>(rules).Build().CreateScope().ServiceProvider
            .GetRequiredService<IKundaliSystemsFacade>();
    }

    [Fact]
    public async Task A_computed_kp_chart_serialises_to_what_the_UI_schema_accepts()
    {
        var section = await Facade(BirthTimeMode.Known, 250.0).GetKpAsync(user, profileId, Token);
        var json = JsonSerializer.Serialize(KundaliKpResponse.From(section), ApiJson);

        UiContractConformanceTests.AssertUiSchemaAccepts("kundali-kp.ts", "kundaliKpSchema", json, "kp-computed");
        using var document = JsonDocument.Parse(json);
        Assert.Equal("computed", document.RootElement.GetProperty("availability").GetString());
        Assert.Equal("Placidus", document.RootElement.GetProperty("houseSystem").GetString());
    }

    [Theory]
    [InlineData(BirthTimeMode.Unknown, 250.0, "birth-time-unknown")]
    [InlineData(BirthTimeMode.Approximate, 250.0, "birth-time-approximate")]
    [InlineData(BirthTimeMode.Known, null, "unvalidated-reference")]
    public async Task A_withheld_kp_chart_states_why_and_parses(BirthTimeMode mode, double? ascendant, string reason)
    {
        var section = await Facade(mode, ascendant).GetKpAsync(user, profileId, Token);
        var json = JsonSerializer.Serialize(KundaliKpResponse.From(section), ApiJson);

        UiContractConformanceTests.AssertUiSchemaAccepts("kundali-kp.ts", "kundaliKpSchema", json, "kp-withheld");
        using var document = JsonDocument.Parse(json);
        Assert.Equal(reason, document.RootElement.GetProperty("reason").GetString());
        Assert.False(document.RootElement.TryGetProperty("cusps", out _));
    }

    [Fact]
    public async Task Ruling_planets_serialise_to_what_the_UI_schema_accepts()
    {
        var at = new DateTimeOffset(2026, 12, 22, 10, 0, 0, TimeSpan.FromHours(5.5));
        var ruling = await Facade(BirthTimeMode.Known, 250.0)
            .GetKpRulingPlanetsAsync(user, at, 28.6139m, 77.209m, "Asia/Kolkata", Token);
        var json = JsonSerializer.Serialize(KundaliKpRulingPlanetsResponse.From(ruling), ApiJson);

        UiContractConformanceTests.AssertUiSchemaAccepts("kundali-kp.ts", "kundaliKpRulingPlanetsSchema", json,
            "kp-ruling");
    }

    [Theory]
    [InlineData(91.0, 0.0, "Asia/Kolkata")]
    [InlineData(0.0, 181.0, "Asia/Kolkata")]
    [InlineData(10.0, 10.0, "Not/AZone")]
    public async Task Ruling_planets_refuse_bad_coordinates_and_zones(double latitude, double longitude, string zone)
    {
        var facade = Facade(BirthTimeMode.Known, 250.0);
        await Assert.ThrowsAsync<ValidationException>(() => facade.GetKpRulingPlanetsAsync(user, null,
            (decimal)latitude, (decimal)longitude, zone, Token));
    }

    /// <summary>The real KP engine behind the port, mapped the way the Integration adapter maps it (test double for
    /// the adapter, which the unit tests do not reference).</summary>
    private sealed class CalculationKpRules : IKundaliKpRules
    {
        private static readonly ServiceProvider Astronomy = new ServiceCollection().AddAstronomy().BuildServiceProvider();

        private static KpEngine Engine => new(Astronomy.GetRequiredService<IEphemeris>(),
            Astronomy.GetRequiredService<IAyanamsa>(), Astronomy.GetRequiredService<ISunEventCalculator>(),
            AscendantCalculator.Validate(AscendantTests.CheckedInReferences()));

        public KundaliKpSection Cast(KundaliEngineInput birth, IReadOnlyList<KundaliEngineGrahaPosition> grahas)
        {
            var chart = Engine.Cast(new KundaliCalculationRequest(birth.BirthDate, birth.BirthTimeMode,
                    birth.BirthTime, birth.Latitude, birth.Longitude, birth.TimezoneId, birth.Ayanamsa),
                grahas.Select(g => (g.Graha, g.SiderealLongitude!.Value, g.Retrograde)).ToArray());
            return new KundaliKpSection(KundaliKpConventions.Ayanamsa, chart.AyanamsaDegrees,
                KundaliKpConventions.HouseSystem, KundaliKpConventions.NodeConvention,
                chart.Planets.Select(p => new KundaliKpPlanet(p.Planet, p.Longitude, Sign(p.Longitude),
                    KundaliNakshatras.Of(p.Longitude).Nakshatra, KundaliNakshatras.Of(p.Longitude).Pada, p.Retrograde,
                    p.House, Lords(p.Lords))).ToArray(),
                chart.Cusps.Select(c => new KundaliKpCusp(c.House, c.Longitude, Sign(c.Longitude),
                    KundaliNakshatras.Of(c.Longitude).Nakshatra, KundaliNakshatras.Of(c.Longitude).Pada,
                    Lords(c.Lords))).ToArray(),
                chart.HouseSignificators.Select(h => new KundaliKpHouseSignificators(h.House, h.Level1, h.Level2,
                    h.Level3, h.Level4)).ToArray(),
                chart.PlanetSignificators.Select(p => new KundaliKpPlanetSignificators(p.Planet, p.StarLord, p.Level1,
                    p.Level2, p.Level3, p.Level4)).ToArray(), []);
        }

        public KundaliKpRulingPlanets RulingPlanets(DateTimeOffset at, decimal latitude, decimal longitude,
            string timezoneId)
        {
            var ruling = Engine.Ruling(at, (double)latitude, (double)longitude, timezoneId);
            return new KundaliKpRulingPlanets(at, timezoneId, ruling.Ascendant,
                ruling.AscendantLords is { } a ? Lords(a) : null, ruling.Moon, Lords(ruling.MoonLords),
                ruling.DayLord, KpRulingPlanetsCalculator.Ordered(ruling.AscendantLords, ruling.MoonLords,
                    ruling.DayLord), []);
        }

        private static string Sign(double longitude) => KundaliSigns.NameOf((int)Math.Floor(longitude / 30.0) % 12);

        private static KundaliKpLords Lords(KpLords lords) =>
            new(lords.SignLord, lords.StarLord, lords.SubLord, lords.SubSubLord);
    }
}
