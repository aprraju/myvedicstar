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

namespace MyVedicStar.Kundali.Tests.Unit;

/// <summary>
/// The published ascendant, end to end through the facade with the REAL engine (analytical provider, the checked-in
/// planetary and ascendant reference sets) and the real rule sets - the values a user sees on the page.
/// </summary>
/// <remarks>
/// The chart is Bengaluru, 14 May 1990 06:45 IST. Its Swiss Ephemeris (3.02.00, Lahiri) values, from
/// https://www.astro.com/cgi/swetest.cgi?arg=-b14.5.1990+-ut1:15:00+-p0123456m+-sid1+-fPL and the matching
/// <c>-house77.5946,12.9716,W</c> query: ascendant Taurus 11°11'57"; Sun Aries 29°16', Moon Sagittarius 15°45',
/// Mercury Aries 14°32', Venus Pisces 17°27', Mars Aquarius 23°32', Jupiter Gemini 15°33', Saturn Capricorn 1°33'.
/// Mean node Capricorn 17°41'. Whole-sign houses from Taurus are therefore Sun 12, Moon 8, Mercury 12, Venus 11,
/// Mars 10, Jupiter 2, Saturn 9, Rahu 9, Ketu 3.
/// </remarks>
public sealed class AscendantPublicationFacadeTests : IDisposable
{
    private static readonly JsonSerializerOptions ApiJson = new() { PropertyNamingPolicy = JsonNamingPolicy.CamelCase };
    private static readonly CancellationToken Token = CancellationToken.None;

    private readonly ClaimsPrincipal user = new(new ClaimsIdentity([], "test"));
    private readonly Guid profileId = Guid.NewGuid();
    private readonly Guid otherProfileId = Guid.NewGuid();
    private readonly IKundaliProfileReader profiles = Substitute.For<IKundaliProfileReader>();
    private readonly IKundaliAstronomyMetadataReader metadata = Substitute.For<IKundaliAstronomyMetadataReader>();
    private readonly ServiceProvider astronomy = new ServiceCollection().AddAstronomy().BuildServiceProvider();
    private readonly IKundaliFacade facade;

    public AscendantPublicationFacadeTests()
    {
        profiles.GetRegisteredAccountIdAsync(user, Token).Returns(Guid.NewGuid());
        profiles.GetAyanamsaAsync(user, Token).Returns("Lahiri");
        profiles.GetDisplayAsync(user, profileId, Token).Returns(new KundaliProfileDisplay("Asha",
            new DateOnly(1990, 5, 14), BirthTimeMode.Known, new TimeOnly(6, 45), null, null, "Bengaluru",
            12.9716m, 77.5946m, "Asia/Kolkata"));
        profiles.GetSnapshotAsync(user, profileId, Token).Returns(new KundaliInputSnapshot(new DateOnly(1990, 5, 14),
            BirthTimeMode.Known, new TimeOnly(6, 45), null, null, 12.9716m, 77.5946m, "Asia/Kolkata", 1));
        // The second side of a comparison: the same chart, so both sides must carry the same Manglik verdict.
        profiles.GetSnapshotAsync(user, otherProfileId, Token).Returns(new KundaliInputSnapshot(
            new DateOnly(1990, 5, 14), BirthTimeMode.Known, new TimeOnly(6, 45), null, null, 12.9716m, 77.5946m,
            "Asia/Kolkata", 1));
        metadata.GetAsync(user, Token).Returns(
            new KundaliAstronomyMetadata("analytical", "analytical", "Lahiri", "WholeSign", "Mean", "Sidereal"));

        var engine = new KundaliEngine(astronomy.GetRequiredService<IEphemeris>(),
            astronomy.GetRequiredService<IAyanamsa>())
        {
            GrahaProvider = astronomy.GetRequiredService<IGrahaPositionsProvider>(),
            PlanetaryReferences = MyVedicStar.Astronomy.Core.PlanetaryReferences.LoadFromAncestors(AppContext.BaseDirectory),
            AscendantReferences = AscendantTests.CheckedInReferences(),
        };

        facade = KundaliTestProvider.Create()
            .With(profiles)
            .With(Substitute.For<IKundaliRepository>())
            .With(Substitute.For<IKundaliAlertRepository>())
            .With(metadata)
            .With<IKundaliCalculationEngine>(new RealEngine(engine))
            .With(Substitute.For<IKundaliResultCache>())
            .With<IKundaliDignityRules>(new RealDignityRules())
            .With<IKundaliAshtakavargaRules>(new RealAshtakavargaRules())
            .With<IKundaliYogaRules>(new RealYogaRules())
            .With<IKundaliShadbalaRules>(new RealShadbalaRules(astronomy))
            .With<IKundaliAshtakootaRules>(new RealAshtakootaRules())
            .BuildFacade();
    }

    public void Dispose() => astronomy.Dispose();

    [Fact]
    public async Task The_overview_publishes_the_ascendant_sign_degree_and_nakshatra()
    {
        var overview = await facade.GetOverviewAsync(user, profileId, Token);

        Assert.NotNull(overview.Ascendant);
        Assert.Equal("Taurus", overview.Ascendant!.Sign);
        // Swiss Ephemeris: 11°11'57" = 11.1991°. The analytical Lahiri differs from Swiss Ephemeris Lahiri by seconds.
        Assert.InRange((double)overview.Ascendant.DegreeWithinSign, 11.19, 11.21);
        Assert.Equal("Rohini", overview.Ascendant.Nakshatra);
        Assert.DoesNotContain(overview.Unsupported, field => field.Path == nameof(KundaliOverview.Ascendant));

        var json = JsonSerializer.Serialize(KundaliOverviewResponse.From(overview), ApiJson);
        UiContractConformanceTests.AssertUiSchemaAccepts(
            "kundali-overview.ts", "kundaliOverviewSchema", json, "overview-with-ascendant");
    }

    [Fact]
    public async Task Every_placed_graha_carries_its_whole_sign_house_from_the_ascendant()
    {
        var section = await facade.GetPlanetsAsync(user, profileId, Token);

        var expected = new Dictionary<string, int>(StringComparer.Ordinal)
        {
            ["Sun"] = 12, ["Moon"] = 8, ["Mercury"] = 12, ["Venus"] = 11, ["Mars"] = 10, ["Jupiter"] = 2, ["Saturn"] = 9,
            // Mean node 287°41' sidereal (Capricorn), Ketu opposite (Cancer).
            ["Rahu"] = 9, ["Ketu"] = 3
        };
        Assert.NotEmpty(section.Planets);
        foreach (var planet in section.Planets)
            Assert.Equal(expected[planet.Planet], planet.House);

        var json = JsonSerializer.Serialize(KundaliPlanetsSectionResponse.From(section), ApiJson);
        UiContractConformanceTests.AssertUiSchemaAccepts(
            "kundali-planets.ts", "kundaliPlanetsSchema", json, "planets-with-houses");
        Assert.DoesNotContain("/house\"", json, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Ashtakavarga_is_scored_once_the_ascendant_and_all_seven_grahas_are_published()
    {
        var section = await facade.GetAshtakavargaAsync(user, profileId, Token);

        Assert.Equal(7, section.Bhinna.Count);
        Assert.Equal(12, section.Sarva.Count);
        // A planet's bindu total is chart-invariant: it is the size of its table over all eight reference points. So the
        // grand total equals the rule set's total for ANY chart - and drops if the ascendant (a reference point) were
        // missing from the map.
        var anyChart = Ashtakavarga.ReferencePoints.ToDictionary(point => point, _ => 0, StringComparer.Ordinal);
        Assert.Equal(Ashtakavarga.ScoredPlanets.Sum(planet => Ashtakavarga.Bhinna(planet, anyChart).Sum()),
            section.Totals.GrandTotal);
        Assert.DoesNotContain(section.Unsupported, field => field.Path == "Ascendant");

        // The Sun's bhinna counts its benefic places from each reference point, the ascendant among them, so it must
        // equal the rule set applied to the Swiss Ephemeris signs above.
        var signs = new Dictionary<string, int>(StringComparer.Ordinal)
        {
            ["Sun"] = 0, ["Moon"] = 8, ["Mars"] = 10, ["Mercury"] = 0, ["Jupiter"] = 2, ["Venus"] = 11, ["Saturn"] = 9,
            ["Ascendant"] = 1
        };
        Assert.Equal(Ashtakavarga.Bhinna("Sun", signs), section.Bhinna["Sun"]);

        // Prastara: eight contributor rows per planet whose column sums are the bhinna, published with the threshold.
        Assert.NotNull(section.Prastara);
        Assert.Equal(7, section.Prastara!.Count);
        var sunRows = section.Prastara["Sun"];
        Assert.Equal(8, sunRows.Count);
        Assert.Equal(section.Bhinna["Sun"], Enumerable.Range(0, 12).Select(sign => sunRows.Values.Sum(row => row[sign])));
        Assert.Equal(28, section.StrongThreshold);

        var json = JsonSerializer.Serialize(KundaliAshtakavargaResponse.From(section), ApiJson);
        UiContractConformanceTests.AssertUiSchemaAccepts(
            "kundali-ashtakavarga.ts", "kundaliAshtakavargaSchema", json, "ashtakavarga-with-ascendant");
        using var doc = JsonDocument.Parse(json);
        Assert.Equal(7, doc.RootElement.GetProperty("prastara").GetArrayLength());
        Assert.Equal("ascendant", doc.RootElement.GetProperty("prastara")[0].GetProperty("contributors")[7]
            .GetProperty("contributor").GetString());
        Assert.All(doc.RootElement.GetProperty("weakSigns").EnumerateArray(), sign =>
        {
            var index = Array.IndexOf(["aries", "taurus", "gemini", "cancer", "leo", "virgo", "libra", "scorpio",
                "sagittarius", "capricorn", "aquarius", "pisces"], sign.GetString());
            Assert.True(section.Sarva[index] < 28);
        });
    }

    [Fact]
    public async Task Manglik_is_evaluated_from_the_ascendant_and_mars_in_the_tenth_is_not_manglik()
    {
        var section = await facade.GetYogasAsync(user, profileId, Token);

        var manglik = Assert.Single(section.Evaluated, yoga => yoga.Code == "manglik");
        Assert.Equal(Yogas.Statuses.NotSatisfied, manglik.Status);
        Assert.True(manglik.Complete);
        Assert.Contains("found 10th", Assert.Single(manglik.Conditions).Text);
        Assert.DoesNotContain(section.NotEvaluated, yoga => yoga.Code == "manglik");

        var json = JsonSerializer.Serialize(KundaliYogasResponse.From(section), ApiJson);
        UiContractConformanceTests.AssertUiSchemaAccepts("kundali-yogas.ts", "kundaliYogasSchema", json,
            "yogas-with-ascendant");
    }

    [Fact]
    public async Task The_comparison_reports_each_sides_manglik_verdict_from_the_same_rule()
    {
        var comparison = await facade.CompareAsync(user, profileId, otherProfileId, null, Token);

        Assert.Equal(Yogas.Statuses.NotSatisfied, comparison.Manglik.StatusA);
        Assert.Equal(Yogas.Statuses.NotSatisfied, comparison.Manglik.StatusB);
    }

    [Fact]
    public async Task Bala_is_complete_for_a_published_chart_and_the_UI_schema_accepts_its_real_values()
    {
        // With every graha and the ascendant published and no planetary war in this chart, all six Shadbala components
        // and all twelve houses are computed: nothing is withheld and the section claims completeness.
        var section = await facade.GetBalaAsync(user, profileId, Token);

        Assert.True(section.Complete);
        Assert.Empty(section.Unsupported);
        Assert.Equal(Shadbala.ScoredPlanets.Count, section.Shadbala.Count);
        foreach (var planet in section.Shadbala)
        {
            Assert.Equal(Shadbala.AllComponents, planet.ComponentsInTotal);
            Assert.Empty(planet.ComponentsWithheld);
            Assert.Equal(planet.Components.Values.Sum(), planet.Total, 10);
            Assert.InRange(planet.Total, 3.0, 12.0);
        }

        Assert.Equal(Enumerable.Range(1, 12), section.BhavaBala.Select(house => house.House));
        foreach (var house in section.BhavaBala)
            Assert.Equal(house.Components.Values.Sum(), house.Total, 10);

        // Bhava Bala's Adhipati is the lord's Shadbala: house 1 is Taurus, ruled by Venus.
        Assert.Equal(section.Shadbala.Single(planet => planet.Planet == "Venus").Total,
            section.BhavaBala[0].Components["Adhipati"], 10);

        var json = JsonSerializer.Serialize(KundaliBalaResponse.From(section), ApiJson);
        UiContractConformanceTests.AssertUiSchemaAccepts("kundali-bala.ts", "kundaliBalaSchema", json,
            "bala-complete-real-chart");
    }

    [Fact]
    public async Task Varshaphal_publishes_the_annual_ascendant_the_muntha_and_the_year_lord()
    {
        var section = await facade.GetVarshaphalAsync(user, profileId, 2026, Token);

        Assert.True(section.Available);
        var chart = section.Chart!;
        Assert.NotNull(chart.AnnualAscendantSiderealLongitude);
        // 36 completed years from a Taurus ascendant: 36 mod 12 = 0, so the Muntha is Taurus.
        Assert.Equal("Taurus", chart.MunthaSign);
        Assert.DoesNotContain(chart.Withheld, field => field.Path == KundaliAnnualChartPaths.Ascendant);
        Assert.DoesNotContain(chart.Withheld, field => field.Path == KundaliAnnualChartPaths.Muntha);
        Assert.DoesNotContain(chart.Withheld, field => field.Path == KundaliAnnualChartPaths.YearLord);
        // The return (14 May 2026 06:48 UT, by day) has Cancer rising. Office-bearers: Venus (Muntha Taurus, Janma lagna
        // Taurus, Tri-rashi of Cancer by day), the Moon (Varsha lagna) and Mars (Dina-ratri: the Sun in Aries). Mars in
        // Aries (10th) and Venus in Taurus (11th) both aspect the lagna; Mars is stronger (VB 17.29 to 15.13).
        Assert.Equal("Mars", chart.YearLord);

        var response = KundaliVarshaphalResponse.From(section);
        Assert.NotNull(response.Chart!.AnnualAscendant);
        Assert.Contains(response.Chart.Values, value => value.Path == "varshaphal/annual/muntha" && value.Value == "Taurus");
        Assert.Contains(response.Chart.Values, value => value.Path == "varshaphal/annual/ascendant"
            && value.Value == response.Chart.AnnualAscendant);
        Assert.Contains(response.Chart.Values, value => value.Path == "varshaphal/annual/year-lord"
            && value.Value == chart.YearLord);
        Assert.DoesNotContain(response.Chart.Withheld, field => field.Path == KundaliAnnualChartPaths.YearLord);

        UiContractConformanceTests.AssertUiSchemaAccepts("kundali-varshaphal.ts", "varshaphalResponseSchema",
            JsonSerializer.Serialize(response, ApiJson), "varshaphal-with-ascendant");
    }

    [Fact]
    public async Task An_unknown_birth_time_still_withholds_the_ascendant_for_that_reason()
    {
        profiles.GetDisplayAsync(user, profileId, Token).Returns(new KundaliProfileDisplay("Asha",
            new DateOnly(1990, 5, 14), BirthTimeMode.Unknown, null, null, null, "Bengaluru", 12.9716m, 77.5946m,
            "Asia/Kolkata"));

        var overview = await facade.GetOverviewAsync(user, profileId, Token);

        Assert.Null(overview.Ascendant);
        Assert.Equal(KundaliUnsupportedReasons.RequiresExactBirthTime,
            Assert.Single(overview.Unsupported, field => field.Path == nameof(KundaliOverview.Ascendant)).Reason);
    }

    /// <summary>
    /// The engine behind the business port, mapped field for field as the Integration adapter maps it. Only the natal and
    /// annual paths are exercised here.
    /// </summary>
    private sealed class RealEngine(KundaliEngine engine) : IKundaliCalculationEngine
    {
        public KundaliEngineResult Calculate(KundaliEngineInput input)
        {
            var result = engine.Calculate(Request(input));
            return new KundaliEngineResult(result.SiderealSunLongitude, result.SiderealMoonLongitude, result.SunSign,
                result.MoonSign,
                result.VimshottariMahadashas?.Select(period => new KundaliEngineDasha(period.Lord, period.StartUtc,
                    period.EndUtc, period.IsRemainder)).ToArray(),
                null, null,
                result.Gaps.Select(gap => new KundaliEngineGap(gap.Path, gap.Reason)).ToArray(),
                Grahas(result.GrahaPositions),
                result.SiderealAscendantLongitude);
        }

        public KundaliEngineAnnualChart CalculateAnnualChart(KundaliAnnualChartQuery query)
        {
            var result = engine.CalculateAnnualChart(Request(query.Input), query.Year, query.KnownReturnUtc);
            return new KundaliEngineAnnualChart(result.Year, result.CompletedYears, result.ReturnInstantUtc,
                result.NatalSunSiderealLongitude, result.AyanamsaDegrees, Grahas(result.Grahas),
                result.Gaps.Select(gap => new KundaliEngineGap(gap.Path, gap.Reason)).ToArray(),
                result.AnnualAscendantSiderealLongitude, result.MunthaSign,
                result.YearLord is { } lord ? new KundaliEngineYearLord(lord.Graha, lord.Rule, lord.VishwaBala) : null);
        }

        public KundaliEngineDashaTimeline CalculateDashaTimeline(KundaliDashaQuery query) =>
            throw new NotSupportedException();

        public KundaliEngineTransits CalculateTransits(KundaliTransitQuery query) => throw new NotSupportedException();

        private static KundaliEngineGrahaPosition[]? Grahas(KundaliGrahaPositions? positions) =>
            positions?.Grahas.Select(graha => new KundaliEngineGrahaPosition(graha.Graha, graha.SiderealLongitude,
                graha.Sign, graha.Reason)).ToArray();

        private static KundaliCalculationRequest Request(KundaliEngineInput input) => new(input.BirthDate,
            input.BirthTimeMode, input.BirthTime, input.Latitude, input.Longitude, input.TimezoneId, input.Ayanamsa);
    }

    private sealed class RealAshtakootaRules : IKundaliAshtakootaRules
    {
        public string RulesVersion => Ashtakoota.RulesVersion;

        public AshtakootaAssessment Assess(AshtakootaSide sideA, AshtakootaSide sideB, string? bride)
        {
            var result = Ashtakoota.Assess(ToCalculation(sideA), ToCalculation(sideB));
            return new AshtakootaAssessment(result.RulesVersion,
                result.Categories.Select(category => new AshtakootaCategoryResult(category.Code, category.Maximum,
                    category.Score, category.Reason, category.Side, category.Note)).ToArray(),
                result.ScoredTotal, result.Certainty);
        }

        private static Ashtakoota.Side ToCalculation(AshtakootaSide side) => side.Available
            ? Ashtakoota.Side.Of(side.SignIndex, side.NakshatraIndex)
            : Ashtakoota.Side.Unavailable(side.UnavailableReason ?? AshtakootaReasons.MoonPositionUnavailable);
    }

    private sealed class RealDignityRules : IKundaliDignityRules
    {
        public IReadOnlyList<string> DignityStates => PlanetaryDignity.Dignities;
        public string DignityOf(string planet, double siderealLongitude) => PlanetaryDignity.Of(planet, siderealLongitude);
        public IReadOnlyList<int> AspectedSigns(string planet, int fromSign) => PlanetaryDignity.AspectedSigns(planet, fromSign);
    }

    private sealed class RealAshtakavargaRules : IKundaliAshtakavargaRules
    {
        public string RulesVersion => Ashtakavarga.RulesVersion;
        public IReadOnlyList<string> ScoredPlanets => Ashtakavarga.ScoredPlanets;
        public IReadOnlyList<int> Bhinna(string planet, IReadOnlyDictionary<string, int> signByReference) =>
            Ashtakavarga.Bhinna(planet, signByReference);
        public IReadOnlyList<int> Sarva(IReadOnlyDictionary<string, int[]> bhinnaByPlanet) =>
            Ashtakavarga.Sarva(bhinnaByPlanet);
        public IReadOnlyDictionary<string, IReadOnlyList<int>> Prastara(string planet,
            IReadOnlyDictionary<string, int> signByReference) =>
            Ashtakavarga.Prastara(planet, signByReference)
                .ToDictionary(pair => pair.Key, pair => (IReadOnlyList<int>)pair.Value, StringComparer.Ordinal);
        public int? SarvaStrongThreshold => Ashtakavarga.SarvaStrongThreshold;
    }

    private sealed class RealYogaRules : IKundaliYogaRules
    {
        public string RulesVersion => Yogas.RulesVersion;
        public IReadOnlyList<string> Statuses =>
            [Yogas.Statuses.Satisfied, Yogas.Statuses.NotSatisfied, Yogas.Statuses.Indeterminate];
        public IReadOnlyList<string> Catalogue => Yogas.CatalogueCodes;

        public KundaliYogaEvaluation Evaluate(IReadOnlyDictionary<string, int> signByGraha,
        IReadOnlyDictionary<string, double> longitudeByGraha)
        {
            var result = Yogas.Evaluate(signByGraha, longitudeByGraha);
            return new KundaliYogaEvaluation(result.RulesVersion, result.Assessments.Select(Map).ToArray(),
                result.Indeterminate.Select(Map).ToArray());
        }

        private static KundaliYogaResult Map(Yogas.Assessment a) => new(a.Code, a.Name, a.Scope, a.Status,
            a.Conditions.Select(c => new KundaliYogaConditionResult(c.Text, c.Truth)).ToArray(),
            a.Supporting, a.Opposing, a.Exceptions, a.Cancellations, a.Complete, a.Reason, a.UntestedComponents);
    }
}
