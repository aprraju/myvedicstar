using System.Net;
using Azure.Core;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using MyVedicStar.Kundali.Business;
using MyVedicStar.Kundali.Integration.RuleEngine;

namespace MyVedicStar.Host.Tests.Integration;

/// <summary>
/// The Rule Engine adapter as the Star host composes it: present only when <c>RuleEngine:BaseUrl</c> is set, calling
/// the configured base address with an app-only bearer token for the configured scope, and turning an engine failure
/// into Star's own yogas rather than an error. The engine is a stub handler; no network is used.
/// </summary>
public sealed class RuleEngineCompositionTests
{
    private const string Scope = "api://00000000-0000-0000-0000-000000000001/.default";

    [Fact]
    public void Without_a_base_url_the_host_uses_stars_own_yogas()
    {
        using var factory = new SharedHostTests.CombinedFactory();
        using var scope = factory.Services.CreateScope();

        Assert.IsNotType<RuleEngineClient>(scope.ServiceProvider.GetRequiredService<IKundaliRuleEngine>());
    }

    [Fact]
    public async Task With_a_base_url_the_host_calls_the_engine_with_a_bearer_token_for_its_scope()
    {
        var handler = new CapturingHandler();
        var credential = new FakeCredential();
        using var factory = new SharedHostTests.CombinedFactory();
        using var configured = factory.WithWebHostBuilder(builder =>
        {
            builder.UseSetting("RuleEngine:BaseUrl", "https://rule-engine.test");
            builder.UseSetting("RuleEngine:Scope", Scope);
            builder.ConfigureTestServices(services =>
            {
                services.AddSingleton(new RuleEngineCredential(credential));
                services.AddHttpClient<IKundaliRuleEngine, RuleEngineClient>().ConfigurePrimaryHttpMessageHandler(() => handler);
            });
        });
        using var scope = configured.Services.CreateScope();
        var engine = scope.ServiceProvider.GetRequiredService<IKundaliRuleEngine>();

        var outcome = await engine.EvaluateNatalAsync(new KundaliRuleEngineChart("v", "Exact", "Lahiri", "WholeSign",
            "MeanNode", "Parashari-WholeSign", null, "birth-time-unknown", []), CancellationToken.None);

        Assert.IsType<RuleEngineClient>(engine);
        Assert.False(outcome.IsAvailable);
        Assert.Equal(KundaliRuleEngineUnavailableReasons.CatalogUnavailable, outcome.UnavailableReason);
        var request = Assert.Single(handler.Requests);
        Assert.Equal("https://rule-engine.test/api/v1/knowledge/catalog?type=Policy&pageSize=100", request.Uri);
        Assert.Equal("Bearer fake-token", request.Authorization);
        Assert.Equal([Scope], credential.Scopes);
    }

    private sealed class CapturingHandler : HttpMessageHandler
    {
        public List<(string Uri, string? Authorization)> Requests { get; } = [];

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Requests.Add((request.RequestUri!.ToString(), request.Headers.Authorization?.ToString()));
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.ServiceUnavailable));
        }
    }

    private sealed class FakeCredential : TokenCredential
    {
        public List<string> Scopes { get; } = [];

        public override AccessToken GetToken(TokenRequestContext requestContext, CancellationToken cancellationToken)
        {
            Scopes.AddRange(requestContext.Scopes);
            return new AccessToken("fake-token", DateTimeOffset.UtcNow.AddHours(1));
        }

        public override ValueTask<AccessToken> GetTokenAsync(TokenRequestContext requestContext, CancellationToken cancellationToken) =>
            new(GetToken(requestContext, cancellationToken));
    }
}
