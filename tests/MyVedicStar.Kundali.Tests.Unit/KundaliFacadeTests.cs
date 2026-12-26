using System.Security.Claims;
using Microsoft.Extensions.DependencyInjection;
using MyVedicStar.Kundali.Business;
using MyVedicStar.Kundali.Shared;
using MyVedicStar.Shared.Exceptions;
using MyVedicStar.VedicProfiles.Shared;
using NSubstitute;

namespace MyVedicStar.Kundali.Tests.Unit;

public sealed class KundaliFacadeTests : IDisposable
{
    private readonly ClaimsPrincipal user = new(new ClaimsIdentity([], "test"));
    private readonly Guid accountId = Guid.NewGuid();
    private readonly Guid profileId = Guid.NewGuid();
    private readonly Guid aggregateId = Guid.NewGuid();
    private readonly Guid revisionId = Guid.NewGuid();
    private readonly IKundaliProfileReader profiles = Substitute.For<IKundaliProfileReader>();
    private readonly IKundaliRepository repository = Substitute.For<IKundaliRepository>();
    private readonly ServiceProvider provider;
    private readonly IKundaliFacade facade;
    private static readonly CancellationToken Token = CancellationToken.None;

    private static readonly KundaliProvenance Provenance =
        new("kundali-foundation-0", "none", "foundation-0", "host", "Lahiri");

    public KundaliFacadeTests()
    {
        profiles.GetRegisteredAccountIdAsync(user, Token).Returns(accountId);
        profiles.GetSnapshotAsync(user, profileId, Token).Returns(Snapshot());
        profiles.GetAyanamsaAsync(user, Token).Returns("Lahiri");

        // api#124: the shared provider, so every Kundali test builds the facade the same way and ValidateOnBuild cannot
        // be forgotten in one file and remembered in another.
        provider = KundaliTestProvider.Create()
            .With(profiles)
            .With(repository)
            .With<TimeProvider>(new FixedClock())
            .With(Substitute.For<IKundaliResultCache>())
            // api#149: the rule sets are supplied explicitly. The container fallbacks refuse to name a RulesVersion,
            // because a version that reaches identity must be a real one; a test that leaves them unregistered would
            // be asserting against a host that cannot produce a key at all, not against the behaviour it names.
            .With<IKundaliAshtakavargaRules>(new UnregisteredAshtakavargaRules())
            .With<IKundaliShadbalaRules>(new UnregisteredShadbalaRules())
            .With<IKundaliYogaRules>(new UnregisteredYogaRules())
            .Build();
        facade = provider.CreateScope().ServiceProvider.GetRequiredService<IKundaliFacade>();
    }

    /// <summary>
    /// api#224: the transit panel reported Saturn and Jupiter longitude and motion as a permanent "Not available".
    /// The facade passed a hardcoded null, null into KundaliTransitGraha, so the values could not be anything else -
    /// and a nullable field with a constant null producer is indistinguishable from a genuinely unsupported value.
    /// </summary>
    /// <remarks>
    /// This asserts the FACADE wiring, not the engine arithmetic (TransitCalculatorTests covers that). Mutation:
    /// restoring the hardcoded null, null turns both assertions red.
    /// </remarks>
    [Fact]
    public async Task Transit_panel_reports_longitude_and_retrograde_for_Saturn_and_Jupiter()
    {
        // A REAL transit engine is injected: the container default withholds every position, so a test built on it
        // would pass for the wrong reason (and fail, as this one did before the stub was added). The engine is made
        // to supply positions and motion; the facade must carry them through rather than substituting null.
        var engineProvider = KundaliTestProvider.Create()
            .With(profiles)
            .With(repository)
            .With<TimeProvider>(new FixedClock())
            .With(Substitute.For<IKundaliResultCache>())
            .With<IKundaliCalculationEngine>(new TransitSupplyingEngine())
            .With<IKundaliAshtakavargaRules>(new UnregisteredAshtakavargaRules())
            .With<IKundaliShadbalaRules>(new UnregisteredShadbalaRules())
            .With<IKundaliYogaRules>(new UnregisteredYogaRules())
            .Build();
        using var scope = engineProvider.CreateScope();
        var transitFacade = scope.ServiceProvider.GetRequiredService<IKundaliFacade>();

        profiles.GetDisplayAsync(user, profileId, Token).Returns(new KundaliProfileDisplay(
            "Test Person", new DateOnly(1990, 3, 15), BirthTimeMode.Known,
            new TimeOnly(6, 45), null, null, "London", 51.5m, -0.12m, "Europe/London"));

        var section = await transitFacade.GetTransitsAsync(user, profileId, null, null, Token);

        Assert.NotNull(section.Saturn);
        Assert.NotNull(section.Jupiter);

        // The engine reported a position; the facade must hand it on. Null here means the facade dropped a value it
        // was given - the exact defect this issue describes.
        Assert.Equal(TransitSupplyingEngine.SaturnLongitude, section.Saturn!.Longitude);
        Assert.Equal(TransitSupplyingEngine.SaturnRetrograde, section.Saturn.IsRetrograde);
        Assert.Equal(TransitSupplyingEngine.JupiterLongitude, section.Jupiter!.Longitude);
        Assert.Equal(TransitSupplyingEngine.JupiterRetrograde, section.Jupiter.IsRetrograde);

        // And the value agrees with the sign it is reported under, so the two are not independent answers.
        Assert.Equal(section.Saturn.Sign,
            MyVedicStar.Kundali.Shared.KundaliSigns.NameOf((int)(section.Saturn.Longitude!.Value / 30d)));
        Assert.Equal(section.Jupiter.Sign,
            MyVedicStar.Kundali.Shared.KundaliSigns.NameOf((int)(section.Jupiter.Longitude!.Value / 30d)));
    }

    /// <summary>Supplies fixed transit positions and motion so the facade has real values to carry or drop.</summary>
    private sealed class TransitSupplyingEngine : IKundaliCalculationEngine
    {
        // 45 degrees = Taurus; 200 degrees = Libra. Chosen so the sign assertion is not trivially satisfied.
        internal const double SaturnLongitude = 45.5;
        internal const bool SaturnRetrograde = true;
        internal const double JupiterLongitude = 200.25;
        internal const bool JupiterRetrograde = false;

        // Read for the natal Moon's sign only; the transit answer below does not depend on it.
        public KundaliEngineResult Calculate(KundaliEngineInput input) => new(null, null, null, null, null, null, null, []);

        public KundaliEngineDashaTimeline CalculateDashaTimeline(KundaliDashaQuery query) =>
            throw new NotSupportedException("This test only exercises transits.");

        public KundaliEngineTransits CalculateTransits(KundaliTransitQuery query) => new(
            MyVedicStar.Kundali.Shared.KundaliSigns.NameOf((int)(SaturnLongitude / 30d)), [],
            MyVedicStar.Kundali.Shared.KundaliSigns.NameOf((int)(JupiterLongitude / 30d)), [],
            null, [], SaturnLongitude, SaturnRetrograde, JupiterLongitude, JupiterRetrograde);

        public KundaliEngineAnnualChart CalculateAnnualChart(KundaliAnnualChartQuery query) =>
            throw new NotSupportedException("This test only exercises transits.");
    }

    [Fact]
    public async Task Get_for_a_foreign_profile_returns_not_found_and_never_leaks_existence()
    {
        profiles.GetSnapshotAsync(user, profileId, Token).Returns((KundaliInputSnapshot?)null);

        await Assert.ThrowsAsync<ResourceNotFoundException>(() => facade.GetAsync(user, profileId, Token));
        await repository.DidNotReceive().GetAsync(Arg.Any<Guid>(), Arg.Any<Guid>(), Arg.Any<long?>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Get_for_an_owned_profile_without_a_kundali_returns_an_empty_state_not_an_error()
    {
        repository.GetAsync(accountId, profileId, Arg.Any<long?>(), Token).Returns((KundaliView?)null);

        var view = await facade.GetAsync(user, profileId, Token);

        Assert.Null(view.CurrentRevision);
        Assert.Equal(profileId, view.Aggregate.ProfileId);
    }

    [Fact]
    public async Task Generate_creates_the_aggregate_when_none_exists()
    {
        repository.GetAsync(accountId, profileId, Arg.Any<long?>(), Token).Returns((KundaliView?)null);
        repository.EnsureAggregateWithRevisionAsync(accountId, profileId, Arg.Any<KundaliInputSnapshot>(),
                Arg.Any<KundaliProvenance>(), Token)
            .Returns(new KundaliView(new KundaliAggregate(aggregateId, profileId, revisionId, 1,
                DateTimeOffset.UnixEpoch, DateTimeOffset.UnixEpoch), Summary()));

        var view = await facade.GenerateAsync(user, profileId, Token);

        Assert.Equal(revisionId, view.CurrentRevision!.RevisionId);
        await repository.Received(1).EnsureAggregateWithRevisionAsync(accountId, profileId,
            Arg.Any<KundaliInputSnapshot>(), Provenance, Token);
    }

    [Fact]
    public async Task Repeated_generation_for_identical_inputs_does_not_enqueue_twice()
    {
        var snapshot = Snapshot();
        var running = new KundaliRevisionSummary(revisionId, 1, KundaliGenerationStatus.Running, null, Provenance,
            snapshot.ComputeHash(), false, true, [], DateTimeOffset.UnixEpoch);
        repository.GetAsync(accountId, profileId, Arg.Any<long?>(), Token)
            .Returns(new KundaliView(new KundaliAggregate(aggregateId, profileId, revisionId, 1,
                DateTimeOffset.UnixEpoch, DateTimeOffset.UnixEpoch), running));

        var view = await facade.GenerateAsync(user, profileId, Token);

        Assert.Equal(KundaliGenerationStatus.Running, view.CurrentRevision!.Status);
        await repository.DidNotReceive().AddRevisionAsync(Arg.Any<Guid>(), Arg.Any<Guid>(), Arg.Any<long>(),
            Arg.Any<KundaliInputSnapshot>(), Arg.Any<KundaliProvenance>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Generation_after_an_edit_adds_a_revision_with_a_compare_and_swap()
    {
        var succeeded = new KundaliRevisionSummary(revisionId, 1, KundaliGenerationStatus.Succeeded, null,
            Provenance, "previoushash", false, false, [], DateTimeOffset.UnixEpoch);
        repository.GetAsync(accountId, profileId, Arg.Any<long?>(), Token)
            .Returns(new KundaliView(new KundaliAggregate(aggregateId, profileId, revisionId, 3,
                DateTimeOffset.UnixEpoch, DateTimeOffset.UnixEpoch), succeeded));
        repository.AddRevisionAsync(accountId, profileId, 3, Arg.Any<KundaliInputSnapshot>(),
                Arg.Any<KundaliProvenance>(), Token)
            .Returns(new KundaliView(new KundaliAggregate(aggregateId, profileId, revisionId, 4,
                DateTimeOffset.UnixEpoch, DateTimeOffset.UnixEpoch), Summary()));

        await facade.GenerateAsync(user, profileId, Token);

        await repository.Received(1).AddRevisionAsync(accountId, profileId, 3, Arg.Any<KundaliInputSnapshot>(),
            Provenance, Token);
    }

    [Fact]
    public async Task Retry_refuses_when_the_current_revision_did_not_fail()
    {
        var succeeded = new KundaliRevisionSummary(revisionId, 1, KundaliGenerationStatus.Succeeded, null,
            Provenance, "h", false, false, [], DateTimeOffset.UnixEpoch);
        repository.GetAsync(accountId, profileId, Arg.Any<long?>(), Token)
            .Returns(new KundaliView(new KundaliAggregate(aggregateId, profileId, revisionId, 1,
                DateTimeOffset.UnixEpoch, DateTimeOffset.UnixEpoch), succeeded));

        var conflict = await Assert.ThrowsAsync<KundaliConflictException>(
            () => facade.RetryAsync(user, profileId, Token));
        Assert.Equal(KundaliErrors.NotRetryable, conflict.PublicMessage);
    }

    [Fact]
    public async Task Retry_is_allowed_for_a_failed_revision()
    {
        var failed = new KundaliRevisionSummary(revisionId, 1, KundaliGenerationStatus.Failed,
            KundaliFailureReasons.EngineError, Provenance, "h", false, false, [], DateTimeOffset.UnixEpoch);
        repository.GetAsync(accountId, profileId, Arg.Any<long?>(), Token)
            .Returns(new KundaliView(new KundaliAggregate(aggregateId, profileId, revisionId, 1,
                DateTimeOffset.UnixEpoch, DateTimeOffset.UnixEpoch), failed));
        repository.AddRevisionAsync(accountId, profileId, 1, Arg.Any<KundaliInputSnapshot>(),
                Arg.Any<KundaliProvenance>(), Token)
            .Returns(new KundaliView(new KundaliAggregate(aggregateId, profileId, revisionId, 2,
                DateTimeOffset.UnixEpoch, DateTimeOffset.UnixEpoch), Summary()));

        var view = await facade.RetryAsync(user, profileId, Token);

        Assert.Equal(2, view.Aggregate.Revision);
    }

    [Fact]
    public async Task An_out_of_range_birth_date_is_refused_before_any_persistence()
    {
        profiles.GetSnapshotAsync(user, profileId, Token).Returns(Snapshot() with { DateOfBirth = new DateOnly(1750, 1, 1) });

        await Assert.ThrowsAsync<ValidationException>(() => facade.GenerateAsync(user, profileId, Token));
        await repository.DidNotReceive().EnsureAggregateWithRevisionAsync(Arg.Any<Guid>(), Arg.Any<Guid>(),
            Arg.Any<KundaliInputSnapshot>(), Arg.Any<KundaliProvenance>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task An_unresolvable_timezone_is_refused()
    {
        profiles.GetSnapshotAsync(user, profileId, Token)
            .Returns(Snapshot() with { TimezoneId = "Mars/Olympus_Mons" });

        await Assert.ThrowsAsync<ValidationException>(() => facade.GenerateAsync(user, profileId, Token));
    }

    [Theory]
    [InlineData("Venus")]
    [InlineData("")]
    [InlineData("north")]
    public async Task An_unsupported_chart_style_is_refused(string chartStyle)
    {
        await Assert.ThrowsAsync<ValidationException>(() =>
            facade.SavePreferencesAsync(user, profileId, chartStyle, 0, Token));
    }

    [Theory]
    [InlineData("North")]
    [InlineData("South")]
    [InlineData("East")]
    public async Task A_supported_chart_style_is_saved_without_touching_results(string chartStyle)
    {
        repository.SavePreferencesAsync(accountId, profileId, chartStyle, 0, Token)
            .Returns(new KundaliPreferences(chartStyle, 1, DateTimeOffset.UnixEpoch));

        var saved = await facade.SavePreferencesAsync(user, profileId, chartStyle, 0, Token);

        Assert.Equal(chartStyle, saved.ChartStyle);
        // Chart style is presentation-only: it must never create a revision or trigger a recalculation.
        await repository.DidNotReceive().AddRevisionAsync(Arg.Any<Guid>(), Arg.Any<Guid>(), Arg.Any<long>(),
            Arg.Any<KundaliInputSnapshot>(), Arg.Any<KundaliProvenance>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Saving_preferences_requires_the_current_revision()
    {
        repository.SavePreferencesAsync(accountId, profileId, "South", 7, Token)
            .Returns(new KundaliPreferences("South", 8, DateTimeOffset.UnixEpoch));

        var saved = await facade.SavePreferencesAsync(user, profileId, "South", 7, Token);

        Assert.Equal(8, saved.Revision);
        await repository.Received(1).SavePreferencesAsync(accountId, profileId, "South", 7, Token);
    }

    [Fact]
    public async Task A_negative_preferences_revision_is_refused()
    {
        await Assert.ThrowsAsync<ValidationException>(() =>
            facade.SavePreferencesAsync(user, profileId, "North", -1, Token));
    }

    [Fact]
    public void Capabilities_are_exposed_through_the_business_facade()
    {
        var report = facade.GetCapabilities();

        Assert.Contains(60, report.ProvisionalDivisionalCharts);
        // All six Shadbala components are built; per-chart withholding is the Bala section's job, not the boundary's.
        Assert.Contains("Chesta", report.SupportedShadbalaComponents);
        Assert.Empty(report.UnsupportedShadbalaComponents);
    }

    private static KundaliInputSnapshot Snapshot() => new(new DateOnly(1990, 4, 12), BirthTimeMode.Known,
        new TimeOnly(6, 15, 0), new TimeOnly(6, 15, 0), new TimeOnly(6, 15, 0), 17.385m, 78.4867m,
        "Asia/Kolkata", 1);

    private KundaliRevisionSummary Summary() => new(revisionId, 1, KundaliGenerationStatus.Pending, null,
        Provenance, Snapshot().ComputeHash(), false, false, [], DateTimeOffset.UnixEpoch);

    public void Dispose() => provider.Dispose();

    [Fact]
    public async Task A_read_reports_the_effective_settings_that_would_apply_now()
    {
        // An empty profile still reports settings, so the shell can render the right style before anything is
        // generated. A null here would force the client to guess.
        var view = await facade.GetAsync(user, profileId, Token);

        Assert.NotNull(view.Settings);
        Assert.Equal("Lahiri", view.Settings!.Ayanamsa);
        Assert.Equal("North", view.Settings.ChartStyle);
    }

    [Fact]
    public async Task A_stored_chart_style_preference_is_reported_rather_than_the_default()
    {
        repository.GetPreferencesAsync(accountId, profileId, Token)
            .Returns(new KundaliPreferences("South", 3, DateTimeOffset.UtcNow));

        var view = await facade.GetAsync(user, profileId, Token);

        // The preference must win over the default, or the shell would silently render the wrong style.
        Assert.Equal("South", view.Settings!.ChartStyle);
    }

    [Fact]
    public async Task Chart_style_never_causes_a_generation()
    {
        repository.GetPreferencesAsync(accountId, profileId, Token)
            .Returns(new KundaliPreferences("East", 3, DateTimeOffset.UtcNow));

        _ = await facade.GetAsync(user, profileId, Token);

        // Style is presentation-only. If reading ever enqueued work, changing a display preference would burn an
        // engine run - the engine is the expensive, slow, rate-limited part of the system.
        await repository.DidNotReceive().AddRevisionAsync(Arg.Any<Guid>(), Arg.Any<Guid>(), Arg.Any<long>(),
            Arg.Any<KundaliInputSnapshot>(), Arg.Any<KundaliProvenance>(), Arg.Any<CancellationToken>());
        await repository.DidNotReceive().EnsureAggregateWithRevisionAsync(Arg.Any<Guid>(), Arg.Any<Guid>(),
            Arg.Any<KundaliInputSnapshot>(), Arg.Any<KundaliProvenance>(), Arg.Any<CancellationToken>());
    }
}

internal sealed class FixedClock : TimeProvider
{
    public override DateTimeOffset GetUtcNow() => new(2026, 11, 17, 12, 0, 0, TimeSpan.Zero);
}


/// <summary>api#149 stand-in rule sets for <see cref="KundaliFacadeTests"/>. They name a real version and return no
/// data, which is what these tests are about: the version must reach identity from a registration that exists.</summary>
internal sealed class UnregisteredAshtakavargaRules : IKundaliAshtakavargaRules
{
    public string RulesVersion => "none";
    public IReadOnlyList<string> ScoredPlanets => [];
    public IReadOnlyList<int> Bhinna(string planet, IReadOnlyDictionary<string, int> signByReference) => [];
    public IReadOnlyList<int> Sarva(IReadOnlyDictionary<string, int[]> bhinnaByPlanet) => [];
}

internal sealed class UnregisteredShadbalaRules : IKundaliShadbalaRules
{
    public string RulesVersion => "none";
    public string Unit => "rupas";
    public IReadOnlyList<string> ScoredPlanets => [];
    public IReadOnlyDictionary<string, string> WithheldComponents =>
        new Dictionary<string, string>(StringComparer.Ordinal);
    public KundaliBalaComputation Compute(KundaliBalaInput input) => new([], [], [], false);
}

internal sealed class UnregisteredYogaRules : IKundaliYogaRules
{
    public string RulesVersion => "none";
    public IReadOnlyList<string> Statuses => [];
    public IReadOnlyList<string> Catalogue => [];
    public KundaliYogaEvaluation Evaluate(IReadOnlyDictionary<string, int> signByGraha,
        IReadOnlyDictionary<string, double> longitudeByGraha) => new("none", [], []);
}
