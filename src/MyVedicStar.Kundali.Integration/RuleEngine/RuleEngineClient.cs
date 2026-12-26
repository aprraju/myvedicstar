using System.Diagnostics;
using System.Net;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text.Json;
using System.Threading.RateLimiting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using MyVedicStar.Caching;
using MyVedicStar.Kundali.Business;
using MyVedicStar.Kundali.Shared;

namespace MyVedicStar.Kundali.Integration.RuleEngine;

/// <summary>
/// The Rule Engine adapter for <see cref="IKundaliRuleEngine"/>. For one chart it:
/// <list type="number">
/// <item>asks the engine for its active release, on every read, so a withdrawn release is never served from a cache;</item>
/// <item>reuses the findings of the same chart and release when they are cached; otherwise:</item>
/// <item>reads the tradition policies of the active release (cached briefly);</item>
/// <item>evaluates the chart once per policy, in parallel (the engine evaluates one policy per call);</item>
/// <item>joins each finding with its rendered template text.</item>
/// </list>
/// Only content is read: the rules' sources and citations are never fetched or forwarded (the engine keeps its
/// provenance for audit), so a warm read costs one release call, and a cold one adds the catalog call (cached) and one
/// evaluation per policy.
/// Every failure becomes <see cref="KundaliRuleEngineOutcome.Unavailable"/>, logged once here as a warning, and opens a
/// short cooldown so an outage does not slow every page. Only the caller's own cancellation propagates.
/// </summary>
/// <remarks>Logs the operation, outcome, status and duration only: never the token or any chart fact.</remarks>
internal sealed partial class RuleEngineClient(
    HttpClient http,
    IOptions<RuleEngineOptions> settings,
    RuleEngineCircuit circuit,
    RuleEngineAccountBudget accounts,
    IApplicationCache cache,
    TimeProvider clock,
    ILogger<RuleEngineClient> logger) : IKundaliRuleEngine
{
    /// <summary>
    /// Backstop only: the key holds every input of an evaluation, so a changed chart or release is a new key. It is
    /// the lifetime of the default cache policy, which would cut a longer one short.
    /// </summary>
    private static readonly TimeSpan FindingsLifetime = TimeSpan.FromHours(2);

    public async Task<KundaliRuleEngineOutcome> EvaluateNatalAsync(Guid accountId, KundaliRuleEngineChart chart, CancellationToken token)
    {
        var options = settings.Value;
        if (!options.Enabled)
            return KundaliRuleEngineOutcome.Unavailable(KundaliRuleEngineUnavailableReasons.Disabled);
        if (circuit.IsOpen)
            return KundaliRuleEngineOutcome.Unavailable(KundaliRuleEngineUnavailableReasons.CircuitOpen);

        var started = Stopwatch.GetTimestamp();
        using var budget = CancellationTokenSource.CreateLinkedTokenSource(token);
        budget.CancelAfter(options.Timeout);
        try
        {
            var (outcome, reused) = await EvaluateAsync(accountId, chart, options, budget.Token);
            if (outcome is null)
            {
                LogAccountLimit(logger);
                return KundaliRuleEngineOutcome.Unavailable(KundaliRuleEngineUnavailableReasons.AccountLimit);
            }

            circuit.Close();
            LogAnswered(logger, reused ? "reused" : "evaluated", outcome.Release, outcome.Findings.Count,
                outcome.Findings.Count(f => f.State == "Present"), Stopwatch.GetElapsedTime(started).TotalMilliseconds);
            return outcome;
        }
        catch (RuleEngineUnavailableException exception)
        {
            return Fail(exception.Reason, exception.Status, started);
        }
        catch (Exception exception) when (!token.IsCancellationRequested
                                          && exception is HttpRequestException or JsonException or OperationCanceledException
                                              or Azure.Identity.AuthenticationFailedException or NotSupportedException)
        {
            // Timeout, connection failure, token failure or an unreadable body. Logged by type only.
            LogException(logger, exception.GetType().Name);
            return Fail(KundaliRuleEngineUnavailableReasons.Unreachable, null, started);
        }
    }

    private KundaliRuleEngineOutcome Fail(string reason, int? status, long started)
    {
        circuit.Open();
        LogUnavailable(logger, reason, status, Stopwatch.GetElapsedTime(started).TotalMilliseconds);
        return KundaliRuleEngineOutcome.Unavailable(reason);
    }

    /// <summary>The outcome is null when the account has used its allowance of new charts.</summary>
    private async Task<(KundaliRuleEngineOutcome? Outcome, bool Reused)> EvaluateAsync(Guid accountId,
        KundaliRuleEngineChart chart, RuleEngineOptions options, CancellationToken token)
    {
        var active = await SendAsync<WireActiveRelease>(
            new HttpRequestMessage(HttpMethod.Get, "api/v1/knowledge/releases/active"), token);
        if (active.ReleaseId is not { Length: > 0 } activeRelease)
            throw new RuleEngineUnavailableException(KundaliRuleEngineUnavailableReasons.CatalogUnavailable, (int)HttpStatusCode.OK);

        var key = FindingsKey(active, chart, options.Locale);
        if (await TryCacheGetAsync<CachedFindings>(key, token) is { } cached)
            return (KundaliRuleEngineOutcome.From(activeRelease, cached.Findings), true);

        if (!accounts.TryTake(accountId))
            return (null, false);

        var policiesKey = PoliciesKey(active);
        var (policies, policiesAreCurrent) = await PoliciesAsync(policiesKey, activeRelease, options, token);
        var responses = await Task.WhenAll(policies.Select(policy =>
            EvaluatePolicyAsync(RuleEngineMapper.ToRequest(chart, policy, options.Locale), policiesKey, token)));

        var release = responses[0].KnowledgeBaseRelease;
        // The engine reports every rule in each call and marks other policies' rules NotApplicable, so each rule's
        // verdict is taken from the call for its own policy.
        var own = responses
            .SelectMany((response, index) => (response.Findings ?? [])
                .Where(f => f.TraditionPolicyId == policies[index])
                .Select(f => (Finding: f, Response: response)))
            .ToArray();
        var findings = own.Select(o => RuleEngineMapper.ToFinding(
                o.Finding,
                (o.Response.Evidence ?? []).GroupBy(e => e.EvidenceId).ToDictionary(g => g.Key, g => g.First(), StringComparer.Ordinal),
                (o.Response.Rendered ?? []).GroupBy(r => r.SectionKey).ToDictionary(g => g.Key, g => g.First().Text, StringComparer.Ordinal)))
            .ToArray();

        foreach (var unmapped in findings.Where(f => !KundaliYogaCatalogue.RuleEngineRules.ContainsKey(f.RuleId))
                     .Select(f => f.RuleId).Distinct(StringComparer.Ordinal))
            LogUnmapped(logger, unmapped);

        // A release activated between the calls answers under another id; such findings are shown but not kept.
        if (policiesAreCurrent && responses.All(response => response.KnowledgeBaseRelease == activeRelease))
            await TryCacheSetAsync(key, new CachedFindings(findings), clock.GetUtcNow() + FindingsLifetime, token);

        return (KundaliRuleEngineOutcome.From(release, findings), false);
    }

    /// <summary>Hashed, so no chart fact appears in a key. The chart holds no name, date, place or profile id.</summary>
    private static string FindingsKey(WireActiveRelease active, KundaliRuleEngineChart chart, string locale) =>
        "kundali:rule-engine:findings:v1:" + Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(
            new { active.ReleaseId, active.ManifestSha256, locale, chart })));

    /// <summary>Per release, so a new release never evaluates with the policy list of the one before.</summary>
    private static string PoliciesKey(WireActiveRelease active) =>
        "kundali:rule-engine:policies:v2:" + Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(
            new { active.ReleaseId, active.ManifestSha256 })));

    /// <summary>
    /// The policy ids, and whether they are those of <paramref name="activeRelease"/>: a release activated since then
    /// answers with its own list, which is used but not kept. An empty catalog means no eligible release.
    /// </summary>
    private async Task<(string[] Ids, bool AreCurrent)> PoliciesAsync(string key, string activeRelease,
        RuleEngineOptions options, CancellationToken token)
    {
        if (await TryCacheGetAsync<CachedPolicies>(key, token) is { Ids.Count: > 0 } cached)
            return ([.. cached.Ids], true);

        var page = await SendAsync<WireCatalogPage>(
            new HttpRequestMessage(HttpMethod.Get, "api/v1/knowledge/catalog?type=Policy&pageSize=100"), token);
        var ids = (page.Items ?? []).Where(i => i.Type == "Policy").Select(i => i.ItemId)
            .Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal).ToArray();
        if (page.ReleaseId is null || ids.Length == 0)
            throw new RuleEngineUnavailableException(KundaliRuleEngineUnavailableReasons.CatalogUnavailable, (int)HttpStatusCode.OK);

        if (page.ReleaseId != activeRelease)
            return (ids, false);

        await TryCacheSetAsync(key, new CachedPolicies(ids), clock.GetUtcNow() + options.PolicyCacheDuration, token);
        return (ids, true);
    }

    private async Task<WireEvaluationResponse> EvaluatePolicyAsync(WireEvaluationRequest request, string policiesKey,
        CancellationToken token)
    {
        try
        {
            return await SendAsync<WireEvaluationResponse>(new HttpRequestMessage(HttpMethod.Post, "api/v1/evaluations")
            {
                Content = JsonContent.Create(request, options: RuleEngineWire.Json),
            }, token);
        }
        catch (RuleEngineUnavailableException exception) when (exception.Status == (int)HttpStatusCode.BadRequest)
        {
            // Most likely a policy the cached list still names but a newly activated release dropped.
            await TryCacheRemoveAsync(policiesKey, token);
            throw;
        }
    }

    private async Task<T> SendAsync<T>(HttpRequestMessage request, CancellationToken token)
    {
        using (request)
        {
            using var response = await http.SendAsync(request, token);
            if (!response.IsSuccessStatusCode)
            {
                throw new RuleEngineUnavailableException(response.StatusCode == HttpStatusCode.ServiceUnavailable
                    ? KundaliRuleEngineUnavailableReasons.CatalogUnavailable
                    : KundaliRuleEngineUnavailableReasons.Unreachable, (int)response.StatusCode);
            }

            return await response.Content.ReadFromJsonAsync<T>(RuleEngineWire.Json, token)
                   ?? throw new RuleEngineUnavailableException(KundaliRuleEngineUnavailableReasons.Unreachable, (int)response.StatusCode);
        }
    }

    private async Task<T?> TryCacheGetAsync<T>(string key, CancellationToken token) where T : class
    {
        try
        {
            return await cache.GetAsync<T>(key, token);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            LogCacheFailure(logger, "read", exception);
            return null;
        }
    }

    private async Task TryCacheSetAsync<T>(string key, T value, DateTimeOffset validUntil, CancellationToken token) where T : class
    {
        try
        {
            await cache.SetAsync(key, value, validUntil, token);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            LogCacheFailure(logger, "write", exception);
        }
    }

    private async Task TryCacheRemoveAsync(string key, CancellationToken token)
    {
        try
        {
            await cache.RemoveAsync(key, token);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            LogCacheFailure(logger, "remove", exception);
        }
    }

    [LoggerMessage(EventId = 7306, Level = LogLevel.Debug,
        Message = "Rule engine catalog cache {Operation} failed; the engine is asked again when needed")]
    private static partial void LogCacheFailure(ILogger logger, string operation, Exception exception);

    [LoggerMessage(EventId = 7301, Level = LogLevel.Information,
        Message = "Rule engine {Outcome} Kundali yogas with release {Release}: {Findings} findings, {Present} present, {DurationMs} ms")]
    private static partial void LogAnswered(ILogger logger, string outcome, string? release, int findings, int present, double durationMs);

    [LoggerMessage(EventId = 7302, Level = LogLevel.Warning,
        Message = "Rule engine unavailable ({Reason}, status {Status}, {DurationMs} ms); Kundali yogas fall back to Star's own rules")]
    private static partial void LogUnavailable(ILogger logger, string reason, int? status, double durationMs);

    [LoggerMessage(EventId = 7305, Level = LogLevel.Information,
        Message = "An account used its allowance of new charts; its Kundali yogas fall back to Star's own rules")]
    private static partial void LogAccountLimit(ILogger logger);

    [LoggerMessage(EventId = 7303, Level = LogLevel.Warning, Message = "Rule engine call failed with {ExceptionType}")]
    private static partial void LogException(ILogger logger, string exceptionType);

    [LoggerMessage(EventId = 7304, Level = LogLevel.Warning,
        Message = "Rule engine rule {RuleId} has no Star mapping and is not shown; add it to KundaliYogaCatalogue.RuleEngineRules")]
    private static partial void LogUnmapped(ILogger logger, string ruleId);
}

/// <summary>A failed engine call, carrying the Star reason and the HTTP status when there was one.</summary>
internal sealed class RuleEngineUnavailableException(string reason, int? status) : Exception(reason)
{
    public string Reason { get; } = reason;

    public int? Status { get; } = status;
}

/// <summary>
/// The engine's cooldown after a failure, per process. While open the engine is skipped and the page uses Star's own
/// rules at once instead of waiting for another timeout.
/// </summary>
internal sealed class RuleEngineCircuit(IOptions<RuleEngineOptions> settings, TimeProvider clock)
{
    private long _openUntilTicks;

    public bool IsOpen => clock.GetUtcNow().UtcTicks < Interlocked.Read(ref _openUntilTicks);

    public void Open() => Interlocked.Exchange(ref _openUntilTicks, (clock.GetUtcNow() + settings.Value.FailureCooldown).UtcTicks);

    public void Close() => Interlocked.Exchange(ref _openUntilTicks, 0);
}

/// <summary>How many new charts each account may still have evaluated this minute, per process.</summary>
internal sealed class RuleEngineAccountBudget(IOptions<RuleEngineOptions> settings) : IDisposable
{
    private readonly PartitionedRateLimiter<Guid> _limiter = PartitionedRateLimiter.Create<Guid, Guid>(account =>
        RateLimitPartition.GetSlidingWindowLimiter(account, _ => new SlidingWindowRateLimiterOptions
        {
            PermitLimit = settings.Value.NewChartsPerAccountPerMinute, Window = TimeSpan.FromMinutes(1), SegmentsPerWindow = 6,
        }));

    public bool TryTake(Guid accountId)
    {
        using var lease = _limiter.AttemptAcquire(accountId);
        return lease.IsAcquired;
    }

    public void Dispose() => _limiter.Dispose();
}

/// <summary>Cached policy ids of the active release.</summary>
internal sealed record CachedPolicies(IReadOnlyList<string> Ids);

/// <summary>Cached findings of one chart under one release.</summary>
internal sealed record CachedFindings(IReadOnlyList<KundaliRuleEngineFinding> Findings);
