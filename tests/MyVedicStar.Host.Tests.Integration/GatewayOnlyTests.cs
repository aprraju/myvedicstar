using System.Net;
using Microsoft.AspNetCore.Hosting;

namespace MyVedicStar.Host.Tests.Integration;

/// <summary>Requests to the container's own address, past the gateway's sign-in check and limits.</summary>
public sealed class GatewayOnlyTests
{
    private const string Secret = "in-memory-secret";
    private const string Header = "X-Origin-Verify";

    private static InMemoryStarHost Host(string mode, string? secret = Secret) => new()
    {
        Extra = builder =>
        {
            builder.UseSetting("Security:GatewayCheck", mode);
            if (secret is not null) builder.UseSetting("Security:OriginVerifySecret", secret);
        },
    };

    private static async Task<HttpStatusCode> StatusAsync(HttpClient client, string path, params string[] values)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, path);
        foreach (var value in values) request.Headers.Add(Header, value);
        using var response = await client.SendAsync(request);
        return response.StatusCode;
    }

    [Fact]
    public async Task Enforced_only_the_gateways_requests_are_served()
    {
        await using var host = Host("Enforce");
        using var client = host.ClientFor("someone");
        const string Path = "/api/v1/vedic-profiles";

        Assert.Equal(HttpStatusCode.OK, await StatusAsync(client, Path, Secret));
        Assert.Equal(HttpStatusCode.Forbidden, await StatusAsync(client, Path));
        Assert.Equal(HttpStatusCode.Forbidden, await StatusAsync(client, Path, ""));
        Assert.Equal(HttpStatusCode.Forbidden, await StatusAsync(client, Path, "forged"));
        Assert.Equal(HttpStatusCode.Forbidden, await StatusAsync(client, Path, Secret, "forged"));
        Assert.Equal(HttpStatusCode.Forbidden, await StatusAsync(client, "/openapi/v1.json"));
        // Near a health path, but not one.
        Assert.Equal(HttpStatusCode.Forbidden, await StatusAsync(client, "/health/live/more"));
    }

    [Theory]
    [InlineData("/health/live")]
    [InlineData("/health/ready")]
    public async Task Health_checks_need_no_gateway(string path)
    {
        await using var host = Host("Enforce");
        using var client = host.CreateClient();
        Assert.NotEqual(HttpStatusCode.Forbidden, await StatusAsync(client, path));
    }

    [Fact]
    public async Task Reported_everything_is_still_served()
    {
        await using var host = Host("Report");
        using var client = host.ClientFor("someone");
        Assert.Equal(HttpStatusCode.OK, await StatusAsync(client, "/api/v1/vedic-profiles"));
        Assert.Equal(HttpStatusCode.OK, await StatusAsync(client, "/api/v1/vedic-profiles", "forged"));
    }

    [Theory]
    [InlineData("Report")]
    [InlineData("Enforce")]
    public async Task A_missing_secret_stops_the_start(string mode)
    {
        // The deployment then keeps the release that works.
        await using var host = Host(mode, secret: null);
        var error = Assert.ThrowsAny<Exception>(() => host.CreateClient());
        Assert.Contains("Security:OriginVerifySecret", error.ToString(), StringComparison.Ordinal);
    }
}
