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
/// api#322 audit gap: GET / GET /api/v1/kundali/{profileId}/alerts is a Kundali endpoint whose response is parsed by
/// the UI's `kundaliAlertsSchema`, and it was missing from the issue's 13-endpoint coverage table entirely.
/// </summary>
public sealed class UiSchemaAlertsTests
{
    private static readonly JsonSerializerOptions ApiJson = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
    };

    private readonly ClaimsPrincipal user = new(new ClaimsIdentity([], "test"));
    private readonly Guid accountId = Guid.NewGuid();
    private readonly Guid profileId = Guid.NewGuid();
    private readonly IKundaliProfileReader profiles = Substitute.For<IKundaliProfileReader>();
    private readonly IKundaliRepository repository = Substitute.For<IKundaliRepository>();
    private readonly IKundaliAlertRepository alerts = Substitute.For<IKundaliAlertRepository>();
    private readonly IKundaliAstronomyMetadataReader metadata = Substitute.For<IKundaliAstronomyMetadataReader>();
    private readonly IKundaliFacade facade;
    private static readonly CancellationToken Token = CancellationToken.None;

    public UiSchemaAlertsTests()
    {
        profiles.GetRegisteredAccountIdAsync(user, Token).Returns(accountId);
        profiles.GetSnapshotAsync(user, profileId, Token).Returns(
            new KundaliInputSnapshot(new DateOnly(1990, 4, 12), BirthTimeMode.Known, new TimeOnly(6, 15, 0),
                new TimeOnly(6, 15, 0), new TimeOnly(6, 15, 0), 13.0827m, 80.2707m, "Asia/Kolkata", 1));
        alerts.GetAsync(accountId, profileId, Token).Returns(
        [
            new KundaliAlertPreference("transit-saturn-ingress", "email",
                new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.Zero),
                new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.Zero))
        ]);

        facade = KundaliTestProvider.Create()
            .With(profiles).With(repository).With(alerts)
            .With(Substitute.For<IKundaliResultCache>())
            .BuildFacade();
    }

    [Fact]
    public async Task Alerts_serialises_to_what_the_UI_schema_accepts()
    {
        var list = await facade.GetAlertsAsync(user, profileId, Token);
        var json = JsonSerializer.Serialize(KundaliAlertsResponse.From(list), ApiJson);
        UiContractConformanceTests.AssertUiSchemaAccepts(
            "kundali-transits.ts", "kundaliAlertsSchema", json, "alerts");
    }

    /// <summary>
    /// Grouping the consents by channel must be LOSSLESS: three event types on the one approved channel collapse to
    /// ONE row carrying all three, and every (channel, eventType) consent the store returned is still present in the
    /// wire payload. The grouped form - not the trivial two-row snapshot - is what must parse against the UI schema.
    /// <para>
    /// A second channel cannot be exercised with real data: <c>KundaliAlertEventTypes.Channels</c> and the UI
    /// <c>kundaliAlertChannelValues</c> are both ["email"] (owner decision #23), so an invented "sms" row would fail
    /// the very schema assertion that makes the test worthwhile. Multi-row behaviour is therefore covered only as
    /// far as the domain allows; the per-channel grouping branch is what three events on one channel pins.
    /// </para>
    /// </summary>
    [Fact]
    public async Task Grouping_alerts_by_channel_drops_no_consent()
    {
        var now = new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);
        alerts.GetAsync(accountId, profileId, Token).Returns(
        [
            new KundaliAlertPreference(KundaliAlertEventTypes.SadeSatiRising, "email", now, now),
            new KundaliAlertPreference(KundaliAlertEventTypes.SaturnIngress, "email", now, now),
            new KundaliAlertPreference(KundaliAlertEventTypes.JupiterIngress, "email", now, now)
        ]);

        var list = await facade.GetAlertsAsync(user, profileId, Token);
        var json = JsonSerializer.Serialize(KundaliAlertsResponse.From(list), ApiJson);

        using var doc = JsonDocument.Parse(json);
        var subscriptions = doc.RootElement.GetProperty("subscriptions");

        // Three consents on the one approved channel collapse to a SINGLE row - the grouping, not a snapshot.
        // (A second channel is not constructible: KundaliAlertEventTypes.Channels is ["email"] and the UI enum
        //  kundaliAlertChannelValues is ['email']; an "sms" row would be rejected by the schema below.)
        Assert.Equal(1, subscriptions.GetArrayLength());
        var row = subscriptions[0];
        Assert.Equal("email", row.GetProperty("channel").GetString());

        var eventTypes = row.GetProperty("eventTypes")
            .EnumerateArray().Select(e => e.GetString()!).ToArray();
        Assert.Equal(3, eventTypes.Length);
        Assert.Equal(
            [
                KundaliAlertEventTypes.JupiterIngress,
                KundaliAlertEventTypes.SadeSatiRising,
                KundaliAlertEventTypes.SaturnIngress
            ],
            eventTypes.OrderBy(t => t, StringComparer.Ordinal).ToArray());

        // Nothing was lost in the reshape: the flattened (channel, eventType) set equals the store's consents.
        var flattened = eventTypes
            .Select(eventType => (Channel: "email", EventType: eventType))
            .OrderBy(p => p.EventType, StringComparer.Ordinal)
            .ToArray();
        var source = list
            .Select(p => (Channel: p.Channel, EventType: p.EventType))
            .OrderBy(p => p.EventType, StringComparer.Ordinal)
            .ToArray();
        Assert.Equal(source, flattened);

        UiContractConformanceTests.AssertUiSchemaAccepts(
            "kundali-transits.ts", "kundaliAlertsSchema", json, "alerts-three-events-one-channel-grouped");
    }

    /// <summary>
    /// What the grouping does with a duplicate (channel, eventType) consent, stated rather than assumed: it does
    /// NOT deduplicate - <c>From</c> maps each stored row's event type into its channel row verbatim, so two rows
    /// with the same event type would appear twice in that channel's <c>eventTypes</c>.
    /// <para>
    /// That is safe only because a duplicate cannot arise: <c>UX_KundaliAlertPreferences_UserProfileEvent</c> is
    /// unique on (UserId, ProfileId, EventType), and <c>GrantAsync</c> upserts keyed by event type after
    /// <c>Distinct</c>. So one row exists per event type and the grouping has nothing to collapse. This test pins
    /// the actual behaviour so that if the index is ever dropped the silence becomes a visible failure here.
    /// </para>
    /// </summary>
    [Fact]
    public void A_duplicate_consent_is_passed_through_by_the_grouping()
    {
        var now = new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);
        var duplicated = new List<KundaliAlertPreference>
        {
            new(KundaliAlertEventTypes.SaturnIngress, "email", now, now),
            new(KundaliAlertEventTypes.SaturnIngress, "email", now, now)
        };

        var json = JsonSerializer.Serialize(KundaliAlertsResponse.From(duplicated), ApiJson);

        using var doc = JsonDocument.Parse(json);
        var subscriptions = doc.RootElement.GetProperty("subscriptions");
        Assert.Equal(1, subscriptions.GetArrayLength());

        // Documented, not desired-by-accident: no dedupe happens in the reshape; the store is what prevents this.
        var eventTypes = subscriptions[0].GetProperty("eventTypes")
            .EnumerateArray().Select(e => e.GetString()).ToArray();
        Assert.Equal(
            [KundaliAlertEventTypes.SaturnIngress, KundaliAlertEventTypes.SaturnIngress],
            eventTypes);

        UiContractConformanceTests.AssertUiSchemaAccepts(
            "kundali-transits.ts", "kundaliAlertsSchema", json, "alerts-duplicate-group");
    }
}
