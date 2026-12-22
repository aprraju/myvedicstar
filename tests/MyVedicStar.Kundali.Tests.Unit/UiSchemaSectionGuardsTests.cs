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
/// api#322 (api-developer9 slice): API-side payload guards for the Kundali sections the UI parses with a zod schema.
/// </summary>
/// <remarks>
/// <para>
/// The sections here are <c>comparison</c>, <c>remedies</c>, <c>reports</c> and <c>varshaphal</c> - the remainder after
/// api-developer3 took bala, dashas, overview and transits and the coordinator guarded capabilities, planets, charts and
/// yogas/ashtakavarga.
/// </para>
/// <para>
/// Every test serialises a response through the same camelCase policy the API uses, then parses that JSON with the
/// real UI schema in <c>packages/contracts/src</c> via node. No test hand-builds a response record: it goes through the
/// production <c>From</c> factory and the real facade, so the payload exercised is the one the UI actually receives.
/// A guard that fails is a finding, not a test to weaken.
/// </para>
/// </remarks>
public sealed class UiSchemaSectionGuardsTests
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
    private readonly IKundaliYogaRules yoga = Substitute.For<IKundaliYogaRules>();
    private readonly IKundaliInterpretationNarrator interpreter = Substitute.For<IKundaliInterpretationNarrator>();
    private readonly IKundaliReportStore reportStore = Substitute.For<IKundaliReportStore>();
    private readonly IKundaliReportRenderer reportRenderer = Substitute.For<IKundaliReportRenderer>();
    private readonly IKundaliFacade facade;
    private static readonly CancellationToken Token = CancellationToken.None;

    private static readonly string[] NineGrahas =
        ["Sun", "Moon", "Mars", "Mercury", "Jupiter", "Venus", "Saturn", "Rahu", "Ketu"];

    public UiSchemaSectionGuardsTests()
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

        // The production reader for a yoga-free remedies section: every graha is withheld, so no finding is
        // evaluated and nothing is emitted. That is the real first-answer shape, not a fixture.
        yoga.RulesVersion.Returns("test-rules-1");
        yoga.Evaluate(Arg.Any<IReadOnlyDictionary<string, int>>(), Arg.Any<IReadOnlyDictionary<string, double>>()).Returns(
            new KundaliYogaEvaluation("test-rules-1", Array.Empty<KundaliYogaResult>(), Array.Empty<KundaliYogaResult>()));

        interpreter.IsEnabled.Returns(false);
        interpreter.Fingerprint.Returns("test-fingerprint");
        interpreter.PromptVersion.Returns("test-prompt");

        facade = KundaliTestProvider.Create()
            .With(profiles).With(repository).With(alerts).With(metadata).With(engine)
            .With<IKundaliYogaRules>(yoga)
            .With<IKundaliInterpretationNarrator>(interpreter)
            .With<IKundaliReportStore>(reportStore)
            .With<IKundaliReportRenderer>(reportRenderer)
            .With<IKundaliAshtakootaRules>(new KundaliAshtakootaTestAdapter())
            .With(Substitute.For<IKundaliResultCache>())
            .BuildFacade();
    }

    [Fact]
    public async Task Remedies_serialises_to_what_the_UI_schema_accepts()
    {
        var section = await facade.GetRemediesAsync(user, profileId, Token);
        var json = JsonSerializer.Serialize(KundaliRemediesResponse.From(section), ApiJson);
        UiContractConformanceTests.AssertUiSchemaAccepts(
            "kundali-remedies.ts", "kundaliRemediesSectionSchema", json, "remedies");
    }

    [Fact]
    public async Task Varshaphal_serialises_to_what_the_UI_schema_accepts()
    {
        // The computed branch, as the facade builds it from an engine answer: published grahas, the withheld ascendant,
        // Muntha and year lord, and a withheld graha.
        engine.CalculateAnnualChart(Arg.Any<KundaliAnnualChartQuery>()).Returns(new KundaliEngineAnnualChart(2026, 36,
            new DateTimeOffset(2026, 4, 11, 21, 3, 9, TimeSpan.Zero), 358.2711, 24.21,
            [new KundaliEngineGrahaPosition("Sun", 358.2711, "Pisces", null),
             new KundaliEngineGrahaPosition("Moon", 72.5, "Gemini", null),
             new KundaliEngineGrahaPosition("Mars", null, null, "unvalidated-reference")],
            [new KundaliEngineGap("varshaphal/annual/ascendant", "unvalidated-reference"),
             new KundaliEngineGap("varshaphal/annual/muntha", "unvalidated-reference"),
             new KundaliEngineGap("varshaphal/annual/year-lord", "unvalidated-reference"),
             new KundaliEngineGap("varshaphal/annual/mars", "unvalidated-reference")],
            AnnualAscendantSiderealLongitude: 358.2711));

        var section = await facade.GetVarshaphalAsync(user, profileId, 2026, Token);
        var json = JsonSerializer.Serialize(KundaliVarshaphalResponse.From(section), ApiJson);
        UiContractConformanceTests.AssertUiSchemaAccepts(
            "kundali-varshaphal.ts", "varshaphalResponseSchema", json, "varshaphal");
        Assert.Contains("\"availability\":\"computed\"", json, StringComparison.Ordinal);
        Assert.DoesNotContain("\"reason\":\"computed\"", json, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Comparison_serialises_to_what_the_UI_schema_accepts()
    {
        var profileB = Guid.NewGuid();
        profiles.GetSnapshotAsync(user, profileB, Token).Returns(
            new KundaliInputSnapshot(new DateOnly(1990, 4, 12), BirthTimeMode.Known, new TimeOnly(6, 15, 0),
                new TimeOnly(6, 15, 0), new TimeOnly(6, 15, 0), 13.0827m, 80.2707m, "Asia/Kolkata", 1));
        var comparison = await facade.CompareAsync(user, profileId, profileB, Token);
        var json = JsonSerializer.Serialize(KundaliAshtakootaComparisonResponse.From(comparison), ApiJson);
        UiContractConformanceTests.AssertUiSchemaAccepts(
            "kundali-comparison.ts", "kundaliAshtakootaComparisonSchema", json, "comparison");
    }

    [Fact]
    public async Task Report_serialises_to_what_the_UI_schema_accepts()
    {
        var reportId = Guid.NewGuid();
        var requestedAt = new DateTimeOffset(2026, 1, 2, 3, 4, 5, TimeSpan.Zero);
        var report = new KundaliReport(
            reportId, profileId, "short", ["overview"], KundaliReportStatus.Ready, 1,
            requestedAt, requestedAt.AddSeconds(1), "https://example.invalid/report.pdf", null,
            Array.Empty<KundaliReportFailure>());
        reportStore.FindAsync(Arg.Any<Guid>(), profileId, reportId, Token).Returns(report);

        var fetched = await facade.GetReportAsync(user, profileId, reportId, Token);
        var json = JsonSerializer.Serialize(KundaliReportResponse.From(fetched), ApiJson);
        UiContractConformanceTests.AssertUiSchemaAccepts(
            "kundali-reports.ts", "reportResponseSchema", json, "report");
    }

    /// <summary>
    /// KUN-17: a READY report as the API publishes it - an API download link with its lease, and a section failure in
    /// the server's <c>{ section, code, detail }</c> shape - through the real UI schema. Requires the UI contract that
    /// binds that failure shape (myvedicstar-ui feat/kundali-reports-panel); this guard is why that PR merges first.
    /// </summary>
    [Fact]
    public async Task A_ready_report_with_a_download_link_and_a_section_failure_serialises_to_the_UI_schema()
    {
        var reportId = Guid.NewGuid();
        var requestedAt = new DateTimeOffset(2026, 1, 2, 3, 4, 5, TimeSpan.Zero);
        reportStore.FindAsync(Arg.Any<Guid>(), profileId, reportId, Token).Returns(new KundaliReport(
            reportId, profileId, "detailed", ["overview", "yogas"], KundaliReportStatus.Ready, 1, requestedAt,
            requestedAt.AddSeconds(1), "kundali-reports/internal.pdf", null,
            [new KundaliReportFailure("yogas", KundaliReportFailureCodes.SectionEmpty)]));

        var fetched = await facade.GetReportAsync(user, profileId, reportId, Token);
        var json = JsonSerializer.Serialize(KundaliReportResponse.From(fetched, ready =>
            $"/api/v1/kundali/{ready.ProfileId}/reports/{ready.ReportId}/download?expires="
            + ready.DownloadExpiresAtUtc!.Value.ToUnixTimeSeconds()), ApiJson);

        Assert.DoesNotContain("internal.pdf", json, StringComparison.Ordinal);
        UiContractConformanceTests.AssertUiSchemaAccepts(
            "kundali-reports.ts", "reportResponseSchema", json, "report-ready-with-failure");
    }

    /// <summary>
    /// KUN-14: the interpretations section with the narrator OFF (production today). Every domain must come back as
    /// a refusal with a reason, never as ready text.
    /// <para>No UI schema check here: the UI contract package has no `kundali-interpretations.ts` (the contracts
    /// directory has no interpretations module), so there is no schema the Kundali page parses the section with.
    /// Asserting one would be inventing a contract. The payload is still serialised so a shape change is visible.</para>
    /// </summary>
    [Fact]
    public async Task Interpretations_with_the_narrator_disabled_never_returns_ready_text()
    {
        var section = await facade.GetInterpretationsAsync(user, profileId, "career", Token);
        Assert.DoesNotContain(section.Sections, entry => entry.Status == KundaliInterpretationStatuses.Ready);

        var json = JsonSerializer.Serialize(KundaliInterpretationsResponse.From(section), ApiJson);
        Assert.Contains("\"sections\"", json, StringComparison.Ordinal);
    }
}
