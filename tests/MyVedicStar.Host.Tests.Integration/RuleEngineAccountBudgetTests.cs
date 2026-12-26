using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Azure.Core;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using MyVedicStar.Kundali.Business;
using MyVedicStar.Kundali.Integration.RuleEngine;
using Xunit;

namespace MyVedicStar.Host.Tests.Integration;

/// <summary>All of Star shares one allowance at the rule engine, so no account may use it up for the others.</summary>
public sealed class RuleEngineAccountBudgetTests
{
    private static async Task<Guid> Create(HttpClient client, string time)
    {
        using var response = await client.PostAsJsonAsync("/api/v1/vedic-profiles", new
        {
            name = "Test Person", dateOfBirth = "1990-05-06", birthTimeMode = "Known", birthTime = time, birthTimeFrom = time,
            birthTimeTo = time, locationName = "Hyderabad", latitude = 17.38, longitude = 78.48, timezoneId = "Asia/Kolkata",
            gender = "Other", relationship = "Son",
        });
        return (await response.EnsureSuccessStatusCode().Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();
    }

    [Fact]
    public async Task One_account_with_many_charts_does_not_take_the_engine_from_the_others()
    {
        var engine = new EngineStub();
        using var host = new InMemoryStarHost
        {
            Extra = builder =>
            {
                builder.UseSetting("RuleEngine:Enabled", "true");
                builder.UseSetting("RuleEngine:BaseUrl", "https://rule-engine.test");
                builder.UseSetting("RuleEngine:Scope", "api://00000000-0000-0000-0000-000000000001/.default");
                builder.ConfigureTestServices(services =>
                {
                    services.AddSingleton(new RuleEngineCredential(new Credential()));
                    services.AddHttpClient<IKundaliRuleEngine, RuleEngineClient>().ConfigurePrimaryHttpMessageHandler(() => engine);
                });
            },
        };
        using var busy = host.ClientFor("busy");
        using var other = host.ClientFor("other");

        for (var i = 0; i < 30; i++)
            Assert.Equal(HttpStatusCode.OK, (await busy.GetAsync(
                $"/api/v1/kundali/{await Create(busy, $"{i % 24:00}:{i * 2:00}:00")}/sections/yogas")).StatusCode);

        Assert.Equal(8 * 5, engine.Evaluations);
        Assert.Equal(0, engine.Rejected);

        Assert.Equal(HttpStatusCode.OK, (await other.GetAsync(
            $"/api/v1/kundali/{await Create(other, "11:12:13")}/sections/yogas")).StatusCode);
        Assert.Equal(9 * 5, engine.Evaluations);
    }

    private sealed class Credential : TokenCredential
    {
        public override AccessToken GetToken(TokenRequestContext context, CancellationToken token) => new("fake", DateTimeOffset.UtcNow.AddHours(1));
        public override ValueTask<AccessToken> GetTokenAsync(TokenRequestContext context, CancellationToken token) => new(GetToken(context, token));
    }

    private sealed class EngineStub : HttpMessageHandler
    {
        private int evaluations, rejected, total;
        public int Evaluations => evaluations;
        public int Rejected => rejected;
        public int Total => total;

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
        {
            Interlocked.Increment(ref total);
            var path = request.RequestUri!.AbsolutePath;
            if (path.EndsWith("/active", StringComparison.Ordinal))
                return Json(new { releaseId = "R1", manifestSha256 = "00" });
            if (path.EndsWith("/catalog", StringComparison.Ordinal))
                return Json(new { releaseId = "R1", items = Enumerable.Range(1, 5).Select(i => new { type = "Policy", itemId = "p" + i }) });
            var body = await request.Content!.ReadAsStringAsync(token);
            foreach (var personal in new[] { "Test Person", "Hyderabad", "1990-05-06", "dateOfBirth", "latitude" })
                Assert.DoesNotContain(personal, body, StringComparison.OrdinalIgnoreCase);
            if (Interlocked.Increment(ref evaluations) > 120)
            {
                Interlocked.Increment(ref rejected);
                return new HttpResponseMessage(HttpStatusCode.TooManyRequests);
            }
            return Json(new { knowledgeBaseRelease = "R1", findings = Array.Empty<object>(), evidence = Array.Empty<object>(), rendered = Array.Empty<object>() });
        }

        private static HttpResponseMessage Json(object value) => new(HttpStatusCode.OK) { Content = JsonContent.Create(value) };
    }
}
