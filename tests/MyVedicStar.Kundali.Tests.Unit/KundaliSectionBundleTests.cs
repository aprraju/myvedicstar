using System.Reflection;
using System.Security.Claims;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using MyVedicStar.API.Contracts;
using MyVedicStar.API.Controllers;
using MyVedicStar.ApiProtection.RateLimiting;
using MyVedicStar.Kundali.Business;
using MyVedicStar.Shared.Exceptions;
using MyVedicStar.VedicProfiles.Shared;
using NSubstitute;
using NSubstitute.ExceptionExtensions;

namespace MyVedicStar.Kundali.Tests.Unit;

/// <summary>Several sections in one request: shared reads happen once, one failure stays with its own section, and
/// ownership is still checked.</summary>
public sealed class KundaliSectionBundleTests
{
    private readonly ClaimsPrincipal user = new(new ClaimsIdentity([], "test"));
    private readonly Guid profileId = Guid.NewGuid();
    private readonly IKundaliProfileReader profiles = Substitute.For<IKundaliProfileReader>();
    private readonly IKundaliAstronomyMetadataReader metadata = Substitute.For<IKundaliAstronomyMetadataReader>();
    private readonly IKundaliCalculationEngine engine = Substitute.For<IKundaliCalculationEngine>();
    private readonly IKundaliDetailsRules rules = Substitute.For<IKundaliDetailsRules>();

    public KundaliSectionBundleTests()
    {
        metadata.GetAsync(user, Arg.Any<CancellationToken>()).Returns(new KundaliAstronomyMetadata("analytical",
            "analytical", "Lahiri", "WholeSign", "Mean", "Sidereal"));
        profiles.GetDisplayAsync(user, profileId, Arg.Any<CancellationToken>()).Returns(new KundaliProfileDisplay(
            "Synthetic", new DateOnly(2000, 3, 21), BirthTimeMode.Unknown, null, null, null, "Synthetic place",
            17.385m, 78.4867m, "Asia/Kolkata"));
        engine.Calculate(Arg.Any<KundaliEngineInput>()).Returns(new KundaliEngineResult(null, null, null, null, null,
            null, null, [new KundaliEngineGap("Ascendant", "requires-exact-birth-time")]));
    }

    private KundaliSectionBundleController Controller(IKundaliDetailsRules? detailsRules = null) =>
        new(KundaliTestProvider.Create().With(profiles).With(metadata).With(engine)
            .With(Substitute.For<IKundaliRepository>()).With(Substitute.For<IKundaliResultCache>())
            .With(detailsRules ?? new RealDetailsRules())
            .Build().CreateScope().ServiceProvider.GetRequiredService<IKundaliPageReads>(),
            NullLogger<KundaliSectionBundleController>.Instance)
        {
            ControllerContext = new() { HttpContext = new DefaultHttpContext { User = user } },
        };

    private static async Task<KundaliSectionBundleResponse> Read(KundaliSectionBundleController controller, Guid profile,
        CancellationToken token, params string[] include) =>
        (KundaliSectionBundleResponse)((OkObjectResult)(await controller.Sections(profile, string.Join(',', include), token)).Result!).Value!;

    [Fact]
    public async Task The_profile_is_read_once_for_all_sections()
    {
        var bundle = await Read(Controller(), profileId, default, "avakhada", "friendship", "avasthas", "karakas:bphs-8");

        Assert.Equal(["avakhada", "friendship", "avasthas", "karakas:bphs-8"], bundle.Sections.Keys);
        Assert.IsType<KundaliAvakhadaResponse>(bundle.Sections["avakhada"]);
        Assert.Empty(bundle.Failed);
        await profiles.Received(1).GetDisplayAsync(user, profileId, Arg.Any<CancellationToken>());
        await metadata.Received(1).GetAsync(user, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task A_section_that_fails_is_named_and_the_others_still_answer()
    {
        rules.BirthMoment(Arg.Any<KundaliEngineInput>()).Throws(new InvalidOperationException("broken"));

        var bundle = await Read(Controller(rules), profileId, default, "basic-details", "friendship");

        Assert.Equal(["basic-details"], bundle.Failed);
        Assert.Equal(["friendship"], bundle.Sections.Keys);
    }

    [Fact]
    public async Task Birth_details_that_one_section_refuses_do_not_stop_the_others()
    {
        rules.BirthMoment(Arg.Any<KundaliEngineInput>()).Throws(new ValidationException("out of range"));

        var bundle = await Read(Controller(rules), profileId, default, "basic-details", "friendship");

        Assert.Equal(["basic-details"], bundle.Failed);
        Assert.Equal(["friendship"], bundle.Sections.Keys);
    }

    [Fact]
    public async Task A_profile_that_is_not_the_callers_is_not_found()
    {
        await Assert.ThrowsAsync<ResourceNotFoundException>(() =>
            Read(Controller(), Guid.NewGuid(), default, "friendship", "avasthas"));
    }

    [Fact]
    public async Task A_cancelled_request_stops_instead_of_reporting_failed_sections()
    {
        using var cancelled = new CancellationTokenSource();
        await cancelled.CancelAsync();
        profiles.GetDisplayAsync(user, profileId, Arg.Any<CancellationToken>())
            .ThrowsAsync(new OperationCanceledException());

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            Read(Controller(), profileId, cancelled.Token, "friendship"));
    }

    [Theory]
    [InlineData]
    [InlineData("friendship", "unknown")]
    [InlineData("friendship:1")]
    [InlineData("charts:0")]
    [InlineData("charts:")]
    [InlineData("interpretations")]
    public async Task A_request_it_does_not_understand_is_refused_before_anything_is_read(params string[] include)
    {
        await Assert.ThrowsAsync<ValidationException>(() => Read(Controller(), profileId, default, include));
        Assert.Empty(profiles.ReceivedCalls());
    }

    [Fact]
    public void It_has_the_stricter_request_limit() =>
        Assert.Equal(RateLimitPolicyNames.AstrologyExpensive,
            typeof(KundaliSectionBundleController).GetCustomAttribute<EnableRateLimitingAttribute>()!.PolicyName);
}
