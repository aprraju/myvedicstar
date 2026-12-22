extern alias SharedHost;
using System.Net;
using System.Net.Http.Headers;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Xunit;

namespace MyVedicStar.Host.Tests.Integration;

/// <summary>
/// Every response crosses APIM and the public internet, so JSON is compressed when the client accepts it; on the
/// wire this matters more than server time.
/// </summary>
public sealed class ResponseCompressionTests
{
    // A JSON document every host serves without a database.
    private const string Path = "/openapi/v1.json";

    [Theory]
    [InlineData("br")]
    [InlineData("gzip")]
    public async Task Json_is_compressed_when_the_client_accepts_it(string encoding)
    {
        await using var factory = new SharedHostTests.CombinedFactory();
        using var response = await SendAsync(factory, encoding);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal([encoding], response.Content.Headers.ContentEncoding);
        Assert.Contains("Accept-Encoding", response.Headers.Vary);
    }

    [Fact]
    public async Task Json_is_sent_uncompressed_to_a_client_that_does_not_ask()
    {
        await using var factory = new SharedHostTests.CombinedFactory();
        using var response = await SendAsync(factory, encoding: null);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Empty(response.Content.Headers.ContentEncoding);
    }

    [Fact]
    public async Task Compression_can_be_disabled_in_configuration()
    {
        await using var factory = new SharedHostTests.CombinedFactory();
        await using var disabled = factory.WithWebHostBuilder(builder => builder.UseSetting(SharedHost::MyVedicStar.API.Hosting.ApiResponseCompression.EnabledKey, "false"));
        using var client = disabled.CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", factory.Token());
        using var request = new HttpRequestMessage(HttpMethod.Get, Path);
        request.Headers.TryAddWithoutValidation("Accept-Encoding", "br, gzip");

        using var response = await client.SendAsync(request);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Empty(response.Content.Headers.ContentEncoding);
    }

    private static async Task<HttpResponseMessage> SendAsync(SharedHostTests.CombinedFactory factory, string? encoding)
    {
        var client = factory.CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", factory.Token());
        var request = new HttpRequestMessage(HttpMethod.Get, Path);
        if (encoding is not null) request.Headers.TryAddWithoutValidation("Accept-Encoding", encoding);
        return await client.SendAsync(request);
    }
}
