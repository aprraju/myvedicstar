using System.ComponentModel.DataAnnotations;

namespace MyVedicStar.Kundali.Integration.RuleEngine;

/// <summary>
/// Where and how Star calls the MyVedicStar Rule Engine (settings section <c>RuleEngine</c>).
/// </summary>
/// <remarks>
/// <list type="bullet">
/// <item><c>RuleEngine:BaseUrl</c> (env <c>RuleEngine__BaseUrl</c>) - the engine's base address. Absent means the
/// engine is not used on this host and the yogas section shows Star's own rules.</item>
/// <item><c>RuleEngine:Scope</c> - the scope of the engine's app registration (<c>api://{appId}/.default</c>). Star
/// gets an app-only token for it with its managed identity; no secret is involved.</item>
/// <item><c>RuleEngine:Enabled</c> - the feature flag; on by default once a base URL is set.</item>
/// <item><c>AZURE_CLIENT_ID</c> - the user-assigned managed identity; without it the default credential chain is used
/// (developer sign-in locally).</item>
/// </list>
/// </remarks>
public sealed class RuleEngineOptions : IValidatableObject
{
    public const string SectionName = "RuleEngine";

    /// <summary>The feature flag. Off means every yoga is Star's own.</summary>
    public bool Enabled { get; set; } = true;

    /// <summary>Base address the <c>api/v1/...</c> routes are appended to.</summary>
    public Uri? BaseUrl { get; set; }

    /// <summary>OAuth scope to request, for example <c>api://{appId}/.default</c>.</summary>
    public string? Scope { get; set; }

    /// <summary>The user-assigned managed identity client id, when one is used.</summary>
    public string? ManagedIdentityClientId { get; set; }

    /// <summary>Whole budget for one yogas read's calls to the engine. The page waits no longer than this.</summary>
    public TimeSpan Timeout { get; set; } = TimeSpan.FromSeconds(5);

    /// <summary>After a failure the engine is skipped for this long, so an outage does not slow every page.</summary>
    public TimeSpan FailureCooldown { get; set; } = TimeSpan.FromSeconds(30);

    /// <summary>New charts one account may have evaluated a minute; a chart already evaluated is reused and not counted.
    /// Each costs one call per policy (5) of the 120 a minute the engine allows all of Star.</summary>
    public int NewChartsPerAccountPerMinute { get; set; } = 8;

    /// <summary>How long the list of tradition policies of the active release is reused.</summary>
    public TimeSpan PolicyCacheDuration { get; set; } = TimeSpan.FromMinutes(5);

    /// <summary>Locale of the rendered interpretation.</summary>
    public string Locale { get; set; } = "en";

    /// <inheritdoc />
    public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        if (BaseUrl is null)
            yield break;
        if (!BaseUrl.IsAbsoluteUri || BaseUrl.Scheme is not ("https" or "http"))
            yield return new ValidationResult("RuleEngine:BaseUrl must be an absolute http(s) URL.", [nameof(BaseUrl)]);
        if (string.IsNullOrWhiteSpace(Scope) || !Scope.EndsWith("/.default", StringComparison.Ordinal))
            yield return new ValidationResult("RuleEngine:Scope must be set to the engine's '/.default' scope.", [nameof(Scope)]);
        if (ManagedIdentityClientId is not null && !Guid.TryParse(ManagedIdentityClientId, out _))
            yield return new ValidationResult("AZURE_CLIENT_ID must be a UUID.", [nameof(ManagedIdentityClientId)]);
        if (Timeout <= TimeSpan.Zero || Timeout > TimeSpan.FromSeconds(30))
            yield return new ValidationResult("RuleEngine:Timeout must be between 0 and 30 seconds.", [nameof(Timeout)]);
        if (FailureCooldown < TimeSpan.Zero || FailureCooldown > TimeSpan.FromMinutes(10))
            yield return new ValidationResult("RuleEngine:FailureCooldown must be between 0 and 10 minutes.", [nameof(FailureCooldown)]);
        if (NewChartsPerAccountPerMinute < 1)
            yield return new ValidationResult("RuleEngine:NewChartsPerAccountPerMinute must be at least 1.", [nameof(NewChartsPerAccountPerMinute)]);
        if (PolicyCacheDuration <= TimeSpan.Zero)
            yield return new ValidationResult("RuleEngine:PolicyCacheDuration must be positive.", [nameof(PolicyCacheDuration)]);
        if (string.IsNullOrWhiteSpace(Locale))
            yield return new ValidationResult("RuleEngine:Locale is required.", [nameof(Locale)]);
    }
}
