using System.ComponentModel.DataAnnotations;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Extensions.Options;
using MyVedicStar.API.Controllers;
using MyVedicStar.ApiProtection.Abstractions;
using MyVedicStar.ApiProtection.Configuration;

namespace MyVedicStar.API.Hosting;

/// <summary>How many heavy requests one user may have running and waiting.</summary>
public sealed class HeavyRequestOptions
{
    public const string SectionName = "HeavyRequests";

    [Range(1, 10_000)]
    public int ConcurrentPerUser { get; set; } = 2;

    [Range(0, 10_000)]
    public int QueuedPerUser { get; set; } = 8;
}

/// <summary>
/// The <see cref="KundaliRateLimitPolicies.Heavy"/> policy. A request-per-minute limit alone still lets one user start
/// the whole minute's allowance at once and take the processor from everyone, so the two limits are chained.
/// </summary>
internal static class HeavyRequestLimiter
{
    private static readonly string[] CalculationParameters = ["at", "year"];

    internal static void AddHeavyRequestPolicy(this RateLimiterOptions options) =>
        options.AddPolicy(KundaliRateLimitPolicies.Heavy, context =>
        {
            var services = context.RequestServices;
            var user = services.GetRequiredService<IClientIdentityResolver>().Resolve(context);
            var limits = services.GetRequiredService<IOptions<ApiProtectionOptions>>().Value.RateLimiting;

            if (!IsHeavy(context))
                return RateLimitPartition.GetSlidingWindowLimiter("standard:" + user,
                    _ => Window(limits.AuthenticatedStandard, autoReplenishment: false));

            var heavy = services.GetRequiredService<IOptions<HeavyRequestOptions>>().Value;
            return RateLimitPartition.Get("heavy:" + user, _ => RateLimiter.CreateChained(
                // First: a request that has to wait is tried twice, and a used permit of the window is never given back.
                new ConcurrencyLimiter(new ConcurrencyLimiterOptions
                {
                    PermitLimit = heavy.ConcurrentPerUser,
                    QueueLimit = heavy.QueuedPerUser,
                    QueueProcessingOrder = QueueProcessingOrder.OldestFirst,
                }),
                // Inside a chain nothing else replenishes the window, so it does so itself.
                new SlidingWindowRateLimiter(Window(limits.ExpensiveAstrology, autoReplenishment: true))));
        });

    /// <summary>
    /// A section route is heavy only with a chosen instant or year. Every other route naming this policy always is.
    /// </summary>
    private static bool IsHeavy(HttpContext context) =>
        context.GetEndpoint()?.Metadata.GetMetadata<OrdinaryWithoutParametersAttribute>() is null
        || CalculationParameters.Any(context.Request.Query.ContainsKey);

    private static SlidingWindowRateLimiterOptions Window(RateLimitPolicyOptions policy, bool autoReplenishment) => new()
    {
        PermitLimit = policy.PermitLimit,
        Window = TimeSpan.FromSeconds(policy.WindowSeconds),
        SegmentsPerWindow = policy.SegmentsPerWindow,
        QueueLimit = policy.QueueLimit,
        AutoReplenishment = autoReplenishment,
    };
}
