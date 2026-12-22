using System.Security.Claims;
using Microsoft.Extensions.DependencyInjection;
using MyVedicStar.Kundali.Business;
using MyVedicStar.Kundali.Shared;
using MyVedicStar.Shared.Exceptions;
using NSubstitute;

namespace MyVedicStar.Kundali.Tests.Unit;

/// <summary>
/// api#210 / api#320: the Varshaphal section the UI reads (sections/varshaphal).
/// </summary>
/// <remarks>
/// <para>api#320 found the route unregistered; these tests keep it reachable and ownership-scoped. api#210 makes it
/// compute: the facade finds the solar return through the engine port, persists it per (profile, revision, year), and
/// casts later reads at the stored instant.</para>
/// </remarks>
public sealed class VarshaphalSectionTests : IDisposable
{
    private static readonly CancellationToken Token = CancellationToken.None;
    private static readonly DateTimeOffset ReturnInstant = new(2026, 8, 13, 22, 41, 7, TimeSpan.Zero);
    private const long Revision = 4;

    private readonly ClaimsPrincipal user = new(new ClaimsIdentity([], "test"));
    private readonly Guid accountId = Guid.NewGuid();
    private readonly Guid profileId = Guid.NewGuid();
    private readonly IKundaliProfileReader profiles = Substitute.For<IKundaliProfileReader>();
    private readonly IKundaliRepository repository = Substitute.For<IKundaliRepository>();
    private readonly IKundaliAstronomyMetadataReader metadata = Substitute.For<IKundaliAstronomyMetadataReader>();
    private readonly IKundaliCalculationEngine engine = Substitute.For<IKundaliCalculationEngine>();
    private readonly IKundaliVarshaphalStore store = Substitute.For<IKundaliVarshaphalStore>();
    private readonly ServiceProvider provider;
    private readonly IKundaliFacade facade;

    public VarshaphalSectionTests()
    {
        profiles.GetRegisteredAccountIdAsync(user, Token).Returns(accountId);
        profiles.GetSnapshotAsync(user, profileId, Token).Returns(new KundaliInputSnapshot(new DateOnly(1985, 8, 14),
            MyVedicStar.VedicProfiles.Shared.BirthTimeMode.Known, new TimeOnly(5, 30), null, null, 17.385m, 78.4867m,
            "Asia/Kolkata", Revision));
        metadata.GetAsync(user, Token).Returns(new KundaliAstronomyMetadata(
            "analytical", "analytical", "Lahiri", "WholeSign", "Mean", "Sidereal"));
        engine.CalculateAnnualChart(Arg.Any<KundaliAnnualChartQuery>()).Returns(call =>
        {
            var query = call.Arg<KundaliAnnualChartQuery>();
            return new KundaliEngineAnnualChart(query.Year, query.Year - 1985, query.KnownReturnUtc ?? ReturnInstant,
                117.6867, 24.21,
                [new KundaliEngineGrahaPosition("Sun", 117.6867, "Cancer", null),
                 new KundaliEngineGrahaPosition("Mars", null, null, "unvalidated-reference")],
                [new KundaliEngineGap("varshaphal/annual/ascendant", "unvalidated-reference"),
                 new KundaliEngineGap("varshaphal/annual/mars", "unvalidated-reference")]);
        });
        store.SaveAsync(accountId, profileId, Arg.Any<KundaliVarshaphal>(), Token)
            .Returns(call => call.Arg<KundaliVarshaphal>());

        provider = KundaliTestProvider.Create()
            .With(profiles)
            .With(repository)
            .With(metadata)
            .With<IKundaliCalculationEngine>(engine)
            .With(Substitute.For<IKundaliResultCache>())
            .With(store)
            .Build();

        facade = provider.CreateScope().ServiceProvider.GetRequiredService<IKundaliFacade>();
    }

    [Fact]
    public async Task A_computed_year_carries_the_return_the_published_grahas_and_every_withheld_value()
    {
        var section = await facade.GetVarshaphalAsync(user, profileId, 2026, Token);

        Assert.True(section.Available);
        var chart = Assert.IsType<KundaliAnnualChart>(section.Chart);
        Assert.Equal(2026, chart.Year);
        Assert.Equal(41, chart.CompletedYears);
        Assert.Equal(Revision, chart.SourceRevision);
        Assert.Equal(ReturnInstant, chart.ReturnInstantUtc);
        // Only grahas the engine published are values; a withheld one is listed with its reason, never dropped.
        Assert.Equal(["Sun"], chart.Grahas.Select(graha => graha.Graha));
        Assert.Contains(chart.Withheld, field => field.Path == "varshaphal/annual/mars");
        Assert.Contains(chart.Withheld, field => field.Path == "varshaphal/annual/ascendant");
    }

    [Fact]
    public async Task The_first_read_of_a_year_persists_the_return_under_the_profile_revision()
    {
        await facade.GetVarshaphalAsync(user, profileId, 2026, Token);

        await store.Received(1).SaveAsync(accountId, profileId, Arg.Is<KundaliVarshaphal>(row =>
            row.Year == 2026 && row.SourceRevision == Revision && row.ReturnInstantUtc == ReturnInstant
            && row.Status == KundaliVarshaphalStatuses.Ready), Token);
    }

    [Fact]
    public async Task A_stored_year_is_cast_at_the_stored_instant_and_not_saved_again()
    {
        var stored = new DateTimeOffset(2026, 8, 13, 22, 40, 0, TimeSpan.Zero);
        store.FindAsync(accountId, profileId, Revision, 2026, Token).Returns(new KundaliVarshaphal(profileId, Revision,
            2026, KundaliVarshaphalStatuses.Ready, null, stored, 117.6867, "Lahiri", DateTimeOffset.UnixEpoch,
            Guid.NewGuid()));

        var section = await facade.GetVarshaphalAsync(user, profileId, 2026, Token);

        engine.Received().CalculateAnnualChart(Arg.Is<KundaliAnnualChartQuery>(query => query.KnownReturnUtc == stored));
        Assert.Equal(stored, section.Chart!.ReturnInstantUtc);
        await store.DidNotReceiveWithAnyArgs().SaveAsync(default, default, default!, default);
    }

    [Theory]
    [InlineData(MyVedicStar.VedicProfiles.Shared.BirthTimeMode.Unknown, KundaliVarshaphalReasons.BirthTimeUnknown)]
    [InlineData(MyVedicStar.VedicProfiles.Shared.BirthTimeMode.Approximate,
        KundaliVarshaphalReasons.BirthTimeApproximate)]
    public async Task An_inexact_birth_time_is_the_gap_naming_which_and_nothing_is_stored(
        MyVedicStar.VedicProfiles.Shared.BirthTimeMode mode, string reason)
    {
        profiles.GetSnapshotAsync(user, profileId, Token).Returns(new KundaliInputSnapshot(new DateOnly(1985, 8, 14),
            mode, null, new TimeOnly(5, 0), new TimeOnly(6, 0), 17.385m, 78.4867m, "Asia/Kolkata", Revision));
        engine.CalculateAnnualChart(Arg.Any<KundaliAnnualChartQuery>()).Returns(new KundaliEngineAnnualChart(2026, 41,
            null, null, null, null, [new KundaliEngineGap("varshaphal/solar-return/instant-utc",
                KundaliEngineReasons.RequiresExactBirthTime)]));

        var section = await facade.GetVarshaphalAsync(user, profileId, 2026, Token);

        Assert.False(section.Available);
        Assert.Null(section.Chart);
        Assert.Equal(reason, section.Reason);
        await store.DidNotReceiveWithAnyArgs().SaveAsync(default, default, default!, default);
    }

    [Fact]
    public async Task An_exact_birth_time_with_no_return_is_a_search_failure_and_not_a_birth_time_fault()
    {
        engine.CalculateAnnualChart(Arg.Any<KundaliAnnualChartQuery>()).Returns(new KundaliEngineAnnualChart(2026, 41,
            null, 117.6867, null, null, [new KundaliEngineGap("varshaphal/solar-return/instant-utc", "not-implemented")]));

        var section = await facade.GetVarshaphalAsync(user, profileId, 2026, Token);

        Assert.Equal(KundaliVarshaphalReasons.SolarReturnNotFound, section.Reason);
    }

    [Theory]
    [InlineData(1985)]
    [InlineData(1970)]
    [InlineData(2136)]
    public async Task A_year_outside_the_served_span_is_a_validation_error(int year)
    {
        await Assert.ThrowsAsync<ValidationException>(() => facade.GetVarshaphalAsync(user, profileId, year, Token));
    }

    [Fact]
    public async Task Without_a_year_the_Varsha_year_running_now_is_served()
    {
        // The fixed test clock is before this year's return (the substitute puts it in August of the requested year),
        // or after it; either way the answer must be the year whose return has most recently happened.
        var now = provider.GetRequiredService<TimeProvider>().GetUtcNow();

        var section = await facade.GetVarshaphalAsync(user, profileId, null, Token);

        var thisYearsReturn = new DateTimeOffset(now.Year, 8, 13, 22, 41, 7, TimeSpan.Zero);
        var expected = thisYearsReturn > now ? now.Year - 1 : now.Year;
        Assert.Equal(Math.Max(expected, 1986), section.Chart!.Year);
    }

    [Fact]
    public async Task A_profile_the_caller_does_not_own_is_a_not_found_exactly_as_a_missing_one()
    {
        // The READ must be ownership-scoped: a route that answered without reading the profile would tell any caller
        // which profile ids exist.
        var foreign = Guid.NewGuid();
        profiles.GetSnapshotAsync(user, foreign, Token).Returns((KundaliInputSnapshot?)null);

        var missing = await Assert.ThrowsAsync<ResourceNotFoundException>(() =>
            facade.GetVarshaphalAsync(user, Guid.NewGuid(), 2026, Token));
        var notOwned = await Assert.ThrowsAsync<ResourceNotFoundException>(() =>
            facade.GetVarshaphalAsync(user, foreign, 2026, Token));

        Assert.Equal(missing.Message, notOwned.Message);
        Assert.Equal(missing.GetType(), notOwned.GetType());
        engine.DidNotReceiveWithAnyArgs().CalculateAnnualChart(default!);
    }

    [Fact]
    public void The_varshaphal_reason_set_is_closed_and_names_no_profile_lookup()
    {
        // A "profile not found" string is NOT a Varshaphal reason (api#320): if it became one, the incident's message
        // would turn into a legitimate capability answer.
        Assert.DoesNotContain(KundaliVarshaphalReasons.All,
            reason => reason.Contains("profile", StringComparison.OrdinalIgnoreCase));
        Assert.Equal(KundaliVarshaphalReasons.All.Count,
            KundaliVarshaphalReasons.All.Distinct(StringComparer.Ordinal).Count());
    }

    public void Dispose() => provider.Dispose();
}
