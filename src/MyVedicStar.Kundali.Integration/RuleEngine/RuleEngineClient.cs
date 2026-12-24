using System.Diagnostics;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using MyVedicStar.Caching;
using MyVedicStar.Kundali.Business;
using MyVedicStar.Kundali.Shared;

namespace MyVedicStar.Kundali.Integration.RuleEngine;

/// <summary>
/// The Rule Engine adapter for <see cref="IKundaliRuleEngine"/>. For one chart it:
/// <list type="number">
/// <item>reads the tradition policies of the active release (cached briefly);</item>
/// <item>evaluates the chart once per policy, in parallel (the engine evaluates one policy per call);</item>
/// <item>joins each finding with its rendered template and its citations (cached per release).</item>
/// </list>
/// Every failure becomes <see cref="KundaliRuleEngineOutcome.Unavailable"/>, logged once here as a warning, and opens a
/// short cooldown so an outage does not slow every page. Only the caller's own cancellation propagates.
/// </summary>
/// <remarks>Logs the operation, outcome, status and duration only: never the token or any chart fact.</remarks>
internal sealed partial class RuleEngineClient(
    HttpClient http,
    IOptions<RuleEngineOptions> settings,
    RuleEngineCircuit circuit,
    IApplicationCache cache,
    TimeProvider clock,
    ILogger<RuleEngineClient> logger) : IKundaliRuleEngine
{
    private const string PoliciesKey = "kundali:rule-engine:policies:v1";
    private const string CitationsKeyPrefix = "kundali:rule-engine:rules:v1:";

    public async Task<KundaliRuleEngineOutcome> EvaluateNatalAsync(KundaliRuleEngineChart chart, CancellationToken token)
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
            var outcome = await EvaluateAsync(chart, options, budget.Token);
            circuit.Close();
            LogEvaluated(logger, outcome.Release, outcome.Findings.Count,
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

    private async Task<KundaliRuleEngineOutcome> EvaluateAsync(KundaliRuleEngineChart chart, RuleEngineOptions options,
        CancellationToken token)
    {
        var policies = await PoliciesAsync(options, token);
        var responses = await Task.WhenAll(policies.Select(policy =>
            EvaluatePolicyAsync(RuleEngineMapper.ToRequest(chart, policy, options.Locale), token)));

        var release = responses[0].KnowledgeBaseRelease;
        // The engine reports every rule in each call and marks other policies' rules NotApplicable, so each rule's
        // verdict is taken from the call for its own policy.
        var own = responses
            .SelectMany((response, index) => (response.Findings ?? [])
                .Where(f => f.TraditionPolicyId == policies[index])
                .Select(f => (Finding: f, Response: response)))
            .ToArray();
        var metadata = await RuleMetadataAsync(release, own.Select(o => o.Finding).ToArray(), options, token);

        var findings = own.Select(o => RuleEngineMapper.ToFinding(
                o.Finding,
                (o.Response.Evidence ?? []).GroupBy(e => e.EvidenceId).ToDictionary(g => g.Key, g => g.First(), StringComparer.Ordinal),
                (o.Response.Rendered ?? []).GroupBy(r => r.SectionKey).ToDictionary(g => g.Key, g => g.First().Text, StringComparer.Ordinal),
                metadata.GetValueOrDefault(RuleKey(o.Finding.RuleId, o.Finding.VariantId))))
            .ToArray();

        foreach (var unmapped in findings.Where(f => !KundaliYogaCatalogue.RuleEngineRules.ContainsKey(f.RuleId))
                     .Select(f => f.RuleId).Distinct(StringComparer.Ordinal))
            LogUnmapped(logger, unmapped);

        return KundaliRuleEngineOutcome.From(release, findings);
    }

    /// <summary>The policy ids of the active release. An empty catalog means no eligible release.</summary>
    private async Task<string[]> PoliciesAsync(RuleEngineOptions options, CancellationToken token)
    {
        if (await TryCacheGetAsync<CachedPolicies>(PoliciesKey, token) is { Ids.Count: > 0 } cached)
            return [.. cached.Ids];

        var page = await SendAsync<WireCatalogPage>(
            new HttpRequestMessage(HttpMethod.Get, "api/v1/knowledge/catalog?type=Policy&pageSize=100"), token);
        var ids = (page.Items ?? []).Where(i => i.Type == "Policy").Select(i => i.ItemId)
            .Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal).ToArray();
        if (page.ReleaseId is null || ids.Length == 0)
            throw new RuleEngineUnavailableException(KundaliRuleEngineUnavailableReasons.CatalogUnavailable, (int)HttpStatusCode.OK);

        await TryCacheSetAsync(PoliciesKey, new CachedPolicies(ids), clock.GetUtcNow() + options.PolicyCacheDuration, token);
        return ids;
    }

    private async Task<WireEvaluationResponse> EvaluatePolicyAsync(WireEvaluationRequest request, CancellationToken token)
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
            await TryCacheRemoveAsync(PoliciesKey, token);
            throw;
        }
    }

    /// <summary>Citations and the modern flag for each rule, read once per release and then reused.</summary>
    private async Task<IReadOnlyDictionary<string, RuleEngineRuleMetadata>> RuleMetadataAsync(string release,
        IReadOnlyList<WireFinding> findings, RuleEngineOptions options, CancellationToken token)
    {
        var key = CitationsKeyPrefix + release;
        var known = (await TryCacheGetAsync<CachedRuleMetadata>(key, token))?.Rules
                    ?? new Dictionary<string, RuleEngineRuleMetadata>(StringComparer.Ordinal);
        var missing = findings.Select(f => (f.RuleId, f.VariantId)).Distinct()
            .Where(r => !known.ContainsKey(RuleKey(r.RuleId, r.VariantId))).ToArray();
        if (missing.Length == 0)
            return known;

        var read = await Task.WhenAll(missing.Select(async rule => (rule, item: await TryReadRuleAsync(rule.RuleId, rule.VariantId, token))));
        var merged = new Dictionary<string, RuleEngineRuleMetadata>(known, StringComparer.Ordinal);
        foreach (var (rule, item) in read.Where(r => r.item is not null && r.item.ReleaseId == release))
            merged[RuleKey(rule.RuleId, rule.VariantId)] = Metadata(item!);

        if (merged.Count > known.Count)
            await TryCacheSetAsync(key, new CachedRuleMetadata(merged), clock.GetUtcNow() + options.CitationCacheDuration, token);
        return merged;
    }

    /// <summary>One rule's catalog entry. A failure here costs only that rule's citation line, never the verdicts.</summary>
    private async Task<WirePublishedItem?> TryReadRuleAsync(string ruleId, string variantId, CancellationToken token)
    {
        try
        {
            return await SendAsync<WirePublishedItem>(new HttpRequestMessage(HttpMethod.Get,
                $"api/v1/knowledge/catalog/Rule/{Uri.EscapeDataString(ruleId)}?variant={Uri.EscapeDataString(variantId)}"), token);
        }
        catch (RuleEngineUnavailableException exception)
        {
            LogCitationUnavailable(logger, ruleId, exception.Status);
            return null;
        }
    }

    private static RuleEngineRuleMetadata Metadata(WirePublishedItem item)
    {
        var category = Category(item.Content);
        var modern = category?.StartsWith("Modern", StringComparison.Ordinal) == true;
        var citations = (item.Sources ?? [])
            .Select(source => new KundaliYogaCitation(source.Title.Trim(), source.Locator))
            .Distinct()
            .ToArray();
        return new RuleEngineRuleMetadata(modern, citations);
    }

    /// <summary>The rule's category, whether the stored content is the definition itself or its artifact envelope.</summary>
    private static string? Category(JsonElement content)
    {
        if (content.ValueKind != JsonValueKind.Object)
            return null;
        if (content.TryGetProperty("category", out var category) && category.ValueKind == JsonValueKind.String)
            return category.GetString();
        return content.TryGetProperty("payload", out var payload) ? Category(payload) : null;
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

    private static string RuleKey(string ruleId, string variantId) => ruleId + "/" + variantId;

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
        Message = "Rule engine evaluated Kundali yogas with release {Release}: {Findings} findings, {Present} present, {DurationMs} ms")]
    private static partial void LogEvaluated(ILogger logger, string? release, int findings, int present, double durationMs);

    [LoggerMessage(EventId = 7302, Level = LogLevel.Warning,
        Message = "Rule engine unavailable ({Reason}, status {Status}, {DurationMs} ms); Kundali yogas fall back to Star's own rules")]
    private static partial void LogUnavailable(ILogger logger, string reason, int? status, double durationMs);

    [LoggerMessage(EventId = 7303, Level = LogLevel.Warning, Message = "Rule engine call failed with {ExceptionType}")]
    private static partial void LogException(ILogger logger, string exceptionType);

    [LoggerMessage(EventId = 7304, Level = LogLevel.Warning,
        Message = "Rule engine rule {RuleId} has no Star mapping and is not shown; add it to KundaliYogaCatalogue.RuleEngineRules")]
    private static partial void LogUnmapped(ILogger logger, string ruleId);

    [LoggerMessage(EventId = 7305, Level = LogLevel.Warning,
        Message = "Rule engine citation read for {RuleId} failed (status {Status}); the verdict is shown without it")]
    private static partial void LogCitationUnavailable(ILogger logger, string ruleId, int? status);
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

/// <summary>Cached policy ids of the active release.</summary>
internal sealed record CachedPolicies(IReadOnlyList<string> Ids);

/// <summary>Cached rule metadata of one release, by <c>ruleId/variantId</c>.</summary>
internal sealed record CachedRuleMetadata(Dictionary<string, RuleEngineRuleMetadata> Rules);
