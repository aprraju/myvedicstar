using System.Net;
using System.Security.Claims;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using MyVedicStar.Caching;
using MyVedicStar.Kundali.Business;
using MyVedicStar.Kundali.Integration;
using MyVedicStar.Kundali.Integration.RuleEngine;
using MyVedicStar.Kundali.Shared;
using MyVedicStar.Kundali.Tests.Unit.RuleEngine;
using MyVedicStar.VedicProfiles.Shared;
using NSubstitute;

namespace MyVedicStar.Kundali.Tests.Unit;

/// <summary>The cached transits and rule engine findings, over the real in-memory application cache, so what is stored
/// is also read back.</summary>
public sealed class KundaliSectionCacheTests : IDisposable
{
    private static readonly CancellationToken Token = CancellationToken.None;

    private readonly MutableClock clock = new();
    private readonly ServiceProvider services;
    private readonly IApplicationCache cache;
    private readonly IKundaliCalculationEngine engine = Substitute.For<IKundaliCalculationEngine>();
    private double? moon = 95;
    private string gap = KundaliEngineReasons.RequiresExactBirthTime;

    public KundaliSectionCacheTests()
    {
        services = new ServiceCollection().AddSingleton<TimeProvider>(clock)
            .AddApplicationCaching(new ConfigurationBuilder().Build()).BuildServiceProvider();
        cache = services.GetRequiredService<IApplicationCache>();
        engine.Calculate(Arg.Any<KundaliEngineInput>())
            .Returns(_ => new KundaliEngineResult(null, null, null, null, null, null, null, []) { SiderealMoonLongitude = moon });
        engine.CalculateTransits(Arg.Any<KundaliTransitQuery>()).Returns(call => Transits(call.Arg<KundaliTransitQuery>().At));
    }

    public void Dispose() => services.Dispose();

    private KundaliEngineTransits Transits(DateTimeOffset at) => new(
        "Pisces", [new("Pisces", at.AddDays(-300), at.AddDays(200)), new("Aries", at.AddDays(200), at.AddDays(730))],
        "Gemini", [new("Gemini", at.AddDays(-90), at.AddDays(120))],
        new KundaliEngineSadeSati("Cancer", at.AddYears(-3), at.AddYears(4), false,
            [new KundaliEngineSadeSatiPhase("peak", "Cancer", at.AddYears(-1), at.AddYears(1))]),
        [new KundaliEngineGap("SadeSati", gap)], 345.123456789, true, 75.5, false);

    /// <summary>One read by a new account of a new profile.</summary>
    private Task<KundaliTransitsSection> Read(string ayanamsa = "Lahiri", DateTimeOffset? at = null)
    {
        var user = new ClaimsPrincipal(new ClaimsIdentity([], "test"));
        var profileId = Guid.NewGuid();
        var profiles = Substitute.For<IKundaliProfileReader>();
        profiles.GetDisplayAsync(user, profileId, Token).Returns(new KundaliProfileDisplay("Synthetic",
            new DateOnly(2001, 1, 1), BirthTimeMode.Known, new TimeOnly(12, 0), null, null, "Nowhere", 0m, 0m, "Etc/UTC"));
        var metadata = Substitute.For<IKundaliAstronomyMetadataReader>();
        metadata.GetAsync(user, Token).Returns(new KundaliAstronomyMetadata("analytical", "analytical", ayanamsa,
            "WholeSign", "Mean", "Sidereal"));
        return KundaliTestProvider.Create().With(profiles).With(Substitute.For<IKundaliRepository>()).With(metadata)
            .With(engine).With<TimeProvider>(clock)
            .With<IKundaliResultCache>(new KundaliResultCacheAdapter(cache, NullLogger<KundaliResultCacheAdapter>.Instance))
            .BuildFacade().GetTransitsAsync(user, profileId, at, null, Token);
    }

    private void Calculated(int times) => engine.Received(times).CalculateTransits(Arg.Any<KundaliTransitQuery>());

    [Fact]
    public async Task Current_transits_are_shared_unchanged_until_they_stop_being_valid()
    {
        var first = await Read();
        clock.Now = clock.Now.AddMinutes(29);
        var second = await Read();

        Calculated(1);
        Assert.Equivalent(first, second, strict: true);
        Assert.Equal(clock.Now.AddMinutes(-29), second.ComputedAt);

        clock.Now = clock.Now.AddMinutes(1);
        var third = await Read();
        Calculated(2);
        Assert.Equal(clock.Now, third.ComputedAt);
    }

    [Fact]
    public async Task Another_moon_sign_a_withheld_moon_and_another_ayanamsa_are_calculated_separately()
    {
        await Read();
        moon = 119.9;   // still Cancer
        await Read();
        Calculated(1);
        moon = 120;
        await Read();
        Calculated(2);
        moon = null;
        await Read();
        Calculated(3);
        await Read("Raman");
        Calculated(4);
    }

    [Fact]
    public async Task An_answer_with_a_withheld_position_is_not_kept()
    {
        gap = KundaliEngineReasons.UnvalidatedReference;
        await Read();
        await Read();
        Calculated(2);
    }

    [Fact]
    public async Task An_asked_for_instant_is_always_calculated_and_never_kept()
    {
        var asked = clock.Now.AddYears(1);
        Assert.Equal(asked, (await Read(at: asked)).ReferenceInstant);
        await Read(at: asked);
        Calculated(2);
        Assert.Equal(clock.Now, (await Read()).ReferenceInstant);
        Calculated(3);
    }

    private static KundaliRuleEngineChart Chart(double sun = 10) => new("v", "Exact", "Lahiri", "WholeSign", "MeanNode",
        "Parashari-WholeSign", 5, null, [new KundaliRuleEnginePlanet("Sun", 0, sun, 1, false, null, 0, 1, null, null)]);

    [Fact]
    public async Task The_findings_of_a_chart_are_reused_while_its_release_is_active()
    {
        var fake = new FakeRuleEngine();
        var client = fake.Client(cache: cache);
        var first = await client.EvaluateNatalAsync(Guid.Empty, Chart(), Token);
        fake.Requests.Clear();
        var second = await client.EvaluateNatalAsync(Guid.Empty, Chart(), Token);

        Assert.Equal(["GET /api/v1/knowledge/releases/active"], fake.Requests);
        Assert.NotEmpty(second.Findings);
        Assert.Equivalent(first, second, strict: true);

        await client.EvaluateNatalAsync(Guid.Empty, Chart(sun: 11), Token);
        Assert.Equal(6, fake.EvaluationRequests.Count);

        fake.ActiveRelease = "MVS-KB-NEXT";
        Assert.Equal("MVS-KB-NEXT", (await client.EvaluateNatalAsync(Guid.Empty, Chart(), Token)).Release);
        Assert.Equal(9, fake.EvaluationRequests.Count);
    }

    [Fact]
    public async Task A_new_release_is_evaluated_with_its_own_policies()
    {
        var fake = new FakeRuleEngine { Policies = [FakeRuleEngine.Lunar, FakeRuleEngine.Mahapurusha] };
        var client = fake.Client(cache: cache);
        await client.EvaluateNatalAsync(Guid.Empty, Chart(), Token);

        fake.ActiveRelease = "MVS-KB-NEXT";
        fake.Policies = [.. fake.Policies, FakeRuleEngine.Modern];
        var next = await client.EvaluateNatalAsync(Guid.Empty, Chart(), Token);

        Assert.Equal(2 + 3, fake.EvaluationRequests.Count);
        Assert.Contains(next.Findings, finding => finding.RuleId == "DOSHA_KAAL_SARP");
    }

    [Fact]
    public async Task Findings_from_another_releases_policy_list_are_not_kept()
    {
        var fake = new FakeRuleEngine { CatalogRelease = "MVS-KB-NEXT" };
        var client = fake.Client(cache: cache);
        await client.EvaluateNatalAsync(Guid.Empty, Chart(), Token);
        fake.CatalogRelease = null;
        await client.EvaluateNatalAsync(Guid.Empty, Chart(), Token);

        Assert.Equal(2, fake.Requests.Count(request => request.EndsWith("/catalog", StringComparison.Ordinal)));
        Assert.Equal(6, fake.EvaluationRequests.Count);
    }

    [Fact]
    public async Task Findings_are_kept_per_language()
    {
        var fake = new FakeRuleEngine();
        foreach (var locale in new[] { "en", "te", "te" })
        {
            await fake.Client(new RuleEngineOptions
            {
                BaseUrl = new Uri("https://rule-engine.test/"), Scope = "api://test/.default", Locale = locale,
            }, cache: cache).EvaluateNatalAsync(Guid.Empty, Chart(), Token);
        }

        Assert.Equal(6, fake.EvaluationRequests.Count);
    }

    [Fact]
    public async Task Cached_findings_are_not_shown_once_the_release_is_withdrawn()
    {
        var fake = new FakeRuleEngine();
        var client = fake.Client(cache: cache);
        await client.EvaluateNatalAsync(Guid.Empty, Chart(), Token);

        fake.FailWith = HttpStatusCode.ServiceUnavailable;
        var outcome = await client.EvaluateNatalAsync(Guid.Empty, Chart(), Token);

        Assert.False(outcome.IsAvailable);
        Assert.Equal(KundaliRuleEngineUnavailableReasons.CatalogUnavailable, outcome.UnavailableReason);
    }

    [Fact]
    public async Task Findings_of_a_release_activated_between_the_calls_are_not_kept()
    {
        var fake = new FakeRuleEngine { EvaluatedRelease = "MVS-KB-NEXT" };
        var client = fake.Client(cache: cache);
        await client.EvaluateNatalAsync(Guid.Empty, Chart(), Token);
        await client.EvaluateNatalAsync(Guid.Empty, Chart(), Token);

        Assert.Equal(6, fake.EvaluationRequests.Count);
    }
}
