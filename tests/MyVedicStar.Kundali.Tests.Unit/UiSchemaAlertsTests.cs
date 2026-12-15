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
}
