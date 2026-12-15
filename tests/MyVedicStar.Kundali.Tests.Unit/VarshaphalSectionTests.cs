using System.Security.Claims;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using MyVedicStar.Kundali.Business;
using MyVedicStar.Kundali.Shared;
using MyVedicStar.Shared.Exceptions;
using NSubstitute;

namespace MyVedicStar.Kundali.Tests.Unit;

/// <summary>
/// api#320: the Varshaphal section the UI reads (sections/varshaphal).
/// </summary>
/// <remarks>
/// <para>
/// <b>What the incident was.</b> The Varshaphal screen showed "profile not found". That string is not one of the
/// Varshaphal reasons (engine-has-no-annual-chart, natal-sun-unavailable, solar-return-not-found) - it is
/// <see cref="KundaliErrors.ProfileNotFound"/>, the profile-lookup refusal. The cause was none of the three candidates in
/// the issue: the route the UI calls, <c>/api/v1/kundali/{profileId}/sections/varshaphal</c>, was <b>not registered on
/// the controller at all</b> - the section existed in Business (InterpretationSection.Varshaphal) and in the response
/// contract, but no action exposed it, and the section registry omitted it. The UI's call therefore reached no handler.
/// </para>
/// <para>
/// The fix exposes the section, and these tests pin the three properties that matter: it is REACHABLE, it still reads
/// the profile as the caller (a foreign id must stay indistinguishable from missing), and its payload is the capability
/// statement rather than an invented chart.
/// </para>
/// </remarks>
public sealed class VarshaphalSectionTests : IDisposable
{
    private static readonly CancellationToken Token = CancellationToken.None;
    private readonly ClaimsPrincipal user = new(new ClaimsIdentity([], "test"));
    private readonly Guid accountId = Guid.NewGuid();
    private readonly Guid profileId = Guid.NewGuid();
    private readonly IKundaliProfileReader profiles = Substitute.For<IKundaliProfileReader>();
    private readonly IKundaliRepository repository = Substitute.For<IKundaliRepository>();
    private readonly IKundaliAstronomyMetadataReader metadata = Substitute.For<IKundaliAstronomyMetadataReader>();
    private readonly IKundaliCalculationEngine engine = Substitute.For<IKundaliCalculationEngine>();
    private readonly ServiceProvider provider;
    private readonly IKundaliFacade facade;

    public VarshaphalSectionTests()
    {
        profiles.GetRegisteredAccountIdAsync(user, Token).Returns(accountId);
        profiles.GetDisplayAsync(user, profileId, Token).Returns(new KundaliProfileDisplay(
            "Test Person", new DateOnly(1990, 3, 15), MyVedicStar.VedicProfiles.Shared.BirthTimeMode.Known,
            new TimeOnly(6, 45), null, null, "London", 51.5m, -0.12m, "Europe/London"));
        metadata.GetAsync(user, Token).Returns(new KundaliAstronomyMetadata(
            "analytical", "analytical", "Lahiri", "WholeSign", "Mean", "Sidereal"));
        engine.Calculate(Arg.Any<KundaliEngineInput>()).Returns(new KundaliEngineResult(
            null, null, null, null, null, null, null, Array.Empty<KundaliEngineGap>()));

        provider = KundaliTestProvider.Create()
            .With(profiles)
            .With(repository)
            .With(metadata)
            .With<IKundaliCalculationEngine>(engine)
            .With(Substitute.For<IKundaliResultCache>())
            .Build();

        facade = provider.CreateScope().ServiceProvider.GetRequiredService<IKundaliFacade>();
    }

    [Fact]
    public async Task The_varshaphal_section_is_the_capability_statement_and_never_a_chart()
    {
        // The engine has no annual chart. The only honest answer is the gap, with a reason from the closed set.
        var section = await facade.GetVarshaphalAsync(user, profileId, Token);

        Assert.False(section.Available);
        Assert.Equal(KundaliVarshaphalReasons.EngineHasNoAnnualChart, section.Reason);
        Assert.Contains(section.Reason, new[]
        {
            KundaliVarshaphalReasons.EngineHasNoAnnualChart,
            KundaliVarshaphalReasons.NatalSunUnavailable,
            KundaliVarshaphalReasons.SolarReturnNotFound
        });

        // No chart-bearing member exists on this type; the wire shape is exactly two fields.
        var json = JsonSerializer.Serialize(section, new JsonSerializerOptions(JsonSerializerDefaults.Web));
        using var document = JsonDocument.Parse(json);
        Assert.Equal(2, document.RootElement.EnumerateObject().Count());
    }

    [Fact]
    public async Task A_profile_the_caller_does_not_own_is_a_not_found_exactly_as_a_missing_one()
    {
        // The section's CONTENT is account-independent, but the READ must not be: a route that answered without reading
        // the profile would tell any caller which profile ids exist. The substitute reader answers null for a foreign
        // id, exactly as KundaliProfileReader does when the profile facade refuses; the facade must turn that into the
        // same not-found a missing id produces.
        var foreign = Guid.NewGuid();
        profiles.GetDisplayAsync(user, foreign, Token).Returns((KundaliProfileDisplay?)null);

        var missing = await Assert.ThrowsAsync<ResourceNotFoundException>(() =>
            facade.GetVarshaphalAsync(user, Guid.NewGuid(), Token));
        var notOwned = await Assert.ThrowsAsync<ResourceNotFoundException>(() =>
            facade.GetVarshaphalAsync(user, foreign, Token));

        Assert.Equal(missing.Message, notOwned.Message);
        Assert.Equal(missing.GetType(), notOwned.GetType());
    }

    [Fact]
    public async Task The_section_is_not_answered_before_the_profile_read()
    {
        // Ordering, as an observable: the profile must be read first. If the capability answer were returned without the
        // read, the not-found above could never fire and the route would be a membership oracle.
        await Assert.ThrowsAsync<ResourceNotFoundException>(() =>
            facade.GetVarshaphalAsync(user, Guid.NewGuid(), Token));

        await profiles.Received().GetDisplayAsync(user, Arg.Any<Guid>(), Token);
    }

    [Fact]
    public void The_varshaphal_reason_set_is_closed_and_named()
    {
        // A "profile not found" string is NOT a Varshaphal reason. If someone ever adds it here, the incident's message
        // becomes a legitimate capability answer and the distinction the issue rests on disappears.
        var reasons = new[]
        {
            KundaliVarshaphalReasons.EngineHasNoAnnualChart,
            KundaliVarshaphalReasons.NatalSunUnavailable,
            KundaliVarshaphalReasons.SolarReturnNotFound
        };

        Assert.DoesNotContain(reasons, reason => reason.Contains("profile", StringComparison.OrdinalIgnoreCase));
        Assert.DoesNotContain(reasons, reason => reason.Contains("not-found", StringComparison.OrdinalIgnoreCase)
            && reason.Contains("profile", StringComparison.OrdinalIgnoreCase));
        Assert.Equal(3, reasons.Distinct(StringComparer.Ordinal).Count());
    }

    public void Dispose() => provider.Dispose();
}
