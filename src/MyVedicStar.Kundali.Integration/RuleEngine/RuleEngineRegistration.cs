using System.ComponentModel.DataAnnotations;
using System.Net.Http.Headers;
using Azure.Core;
using Azure.Identity;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;
using MyVedicStar.Kundali.Business;

namespace MyVedicStar.Kundali.Integration.RuleEngine;

/// <summary>
/// Adds an app-only bearer token for the Rule Engine to every call. The token comes from Star's managed identity for
/// the engine's scope; the credential caches it until shortly before it expires. It is never logged.
/// </summary>
internal sealed class RuleEngineAuthorizationHandler(RuleEngineCredential credential, IOptions<RuleEngineOptions> settings)
    : DelegatingHandler
{
    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        var access = await credential.Value.GetTokenAsync(new TokenRequestContext([settings.Value.Scope!]), cancellationToken);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", access.Token);
        return await base.SendAsync(request, cancellationToken);
    }
}

/// <summary>The credential used for the engine: the user-assigned managed identity when <c>AZURE_CLIENT_ID</c> is set,
/// otherwise the default chain (a developer's own sign-in locally).</summary>
internal sealed class RuleEngineCredential(TokenCredential value)
{
    public TokenCredential Value { get; } = value;
}

public static class RuleEngineRegistration
{
    /// <summary>
    /// Replaces the business default with the Rule Engine adapter when <c>RuleEngine:BaseUrl</c> is configured. Without
    /// it nothing is registered and the yogas section uses Star's own rules.
    /// </summary>
    public static IServiceCollection AddKundaliRuleEngine(this IServiceCollection services, IConfiguration configuration)
    {
        if (string.IsNullOrWhiteSpace(configuration[$"{RuleEngineOptions.SectionName}:BaseUrl"]))
            return services;

        services.AddOptions<RuleEngineOptions>()
            .Bind(configuration.GetSection(RuleEngineOptions.SectionName))
            .Configure(options => options.ManagedIdentityClientId ??= configuration["AZURE_CLIENT_ID"])
            .Validate(options => !options.Validate(new ValidationContext(options)).Any(),
                "Rule engine settings are invalid: RuleEngine:BaseUrl must be an absolute URL, RuleEngine:Scope the engine's '/.default' scope, AZURE_CLIENT_ID a UUID, and the timeouts in range.")
            .ValidateOnStart();

        services.TryAddSingleton(TimeProvider.System);
        services.TryAddSingleton(provider =>
        {
            var options = provider.GetRequiredService<IOptions<RuleEngineOptions>>().Value;
            return new RuleEngineCredential(options.ManagedIdentityClientId is { } clientId
                ? new ManagedIdentityCredential(ManagedIdentityId.FromUserAssignedClientId(clientId))
                : new DefaultAzureCredential());
        });
        services.AddSingleton<RuleEngineCircuit>();
        services.AddSingleton<RuleEngineAccountBudget>();
        services.AddTransient<RuleEngineAuthorizationHandler>();
        services.AddHttpClient<IKundaliRuleEngine, RuleEngineClient>((provider, client) =>
            {
                var options = provider.GetRequiredService<IOptions<RuleEngineOptions>>().Value;
                var baseUrl = options.BaseUrl!.ToString();
                client.BaseAddress = new Uri(baseUrl.EndsWith('/') ? baseUrl : baseUrl + "/");
                // The client's own budget (RuleEngineOptions.Timeout) ends the call first; this is only a backstop.
                client.Timeout = options.Timeout + TimeSpan.FromSeconds(5);
            })
            .AddHttpMessageHandler<RuleEngineAuthorizationHandler>();
        return services;
    }
}
