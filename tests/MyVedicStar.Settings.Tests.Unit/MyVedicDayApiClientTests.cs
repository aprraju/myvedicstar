using System.Net;
using System.Text;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging.Abstractions;
using MyVedicStar.Settings.Integration;
using MyVedicStar.Shared.Exceptions;

namespace MyVedicStar.Settings.Tests.Unit;

/// <summary>Star asks the MyVedicDay API for traditions and timezones; these pin the calls and their failure mapping.</summary>
public sealed class MyVedicDayApiClientTests
{
    private static readonly Uri BaseUrl = new("https://gateway.example.com/myvedicday/");

    [Fact]
    public async Task Tradition_keys_come_from_the_traditions_route_in_display_order()
    {
        var handler = new RecordingHandler(HttpStatusCode.OK,
            """{"language":"en","traditions":[{"key":"telugu","name":"Telugu","description":null},{"key":"tamil","name":"Tamil","description":"x"}]}""");

        var keys = await Client(handler).GetTraditionKeysAsync(CancellationToken.None);

        Assert.Equal(["telugu", "tamil"], keys);
        Assert.Equal("https://gateway.example.com/myvedicday/api/v1/traditions", handler.Request!.RequestUri!.ToString());
    }

    [Fact]
    public async Task Timezone_is_requested_with_invariant_coordinates()
    {
        var handler = new RecordingHandler(HttpStatusCode.OK, """{"timeZone":"Asia/Kolkata"}""");
        var previous = System.Globalization.CultureInfo.CurrentCulture;
        System.Globalization.CultureInfo.CurrentCulture = new System.Globalization.CultureInfo("de-DE");
        try
        {
            var zone = await Client(handler).GetTimeZoneAsync(17.385, 78.4867, CancellationToken.None);

            Assert.Equal("Asia/Kolkata", zone);
            Assert.Equal("https://gateway.example.com/myvedicday/api/v1/locations/timezone?latitude=17.385&longitude=78.4867",
                handler.Request!.RequestUri!.ToString());
        }
        finally { System.Globalization.CultureInfo.CurrentCulture = previous; }
    }

    [Theory]
    [InlineData(HttpStatusCode.ServiceUnavailable)]
    [InlineData(HttpStatusCode.Unauthorized)]
    [InlineData(HttpStatusCode.InternalServerError)]
    public async Task A_failed_Day_call_is_a_retryable_integration_failure(HttpStatusCode status)
    {
        var client = Client(new RecordingHandler(status, "{}"));

        var traditions = await Assert.ThrowsAsync<IntegrationException>(() => client.GetTraditionKeysAsync(CancellationToken.None));
        var timezone = await Assert.ThrowsAsync<IntegrationException>(() => client.GetTimeZoneAsync(1, 2, CancellationToken.None));

        Assert.Equal(MyVedicDayApiClient.TraditionsUnavailable, traditions.PublicMessage);
        Assert.Equal(MyVedicDayApiClient.LocationValidationUnavailable, timezone.PublicMessage);
    }

    [Fact]
    public async Task An_unreachable_Day_API_is_a_retryable_integration_failure()
    {
        var client = Client(new ThrowingHandler());

        await Assert.ThrowsAsync<IntegrationException>(() => client.GetTraditionKeysAsync(CancellationToken.None));
    }

    [Fact]
    public async Task The_callers_bearer_token_is_forwarded()
    {
        var recorder = new RecordingHandler(HttpStatusCode.OK, """{"timeZone":"UTC"}""");
        var context = new DefaultHttpContext();
        context.Request.Headers.Authorization = "Bearer user-token";
        var forward = new ForwardCallerAuthorizationHandler(new HttpContextAccessor { HttpContext = context }) { InnerHandler = recorder };

        await new MyVedicDayApiClient(new HttpClient(forward) { BaseAddress = BaseUrl }, NullLogger<MyVedicDayApiClient>.Instance)
            .GetTimeZoneAsync(0, 0, CancellationToken.None);

        Assert.Equal("Bearer", recorder.Request!.Headers.Authorization!.Scheme);
        Assert.Equal("user-token", recorder.Request.Headers.Authorization.Parameter);
    }

    [Fact]
    public async Task Saved_location_matches_only_the_timezone_Day_resolves()
    {
        var validator = new SavedLocationValidator(Client(new RecordingHandler(HttpStatusCode.OK, """{"timeZone":"America/Chicago"}""")));

        Assert.True(await validator.HasMatchingTimeZoneAsync(30.27, -97.74, "America/Chicago", CancellationToken.None));
        Assert.False(await validator.HasMatchingTimeZoneAsync(30.27, -97.74, "America/New_York", CancellationToken.None));
    }

    private static MyVedicDayApiClient Client(HttpMessageHandler handler) =>
        new(new HttpClient(handler) { BaseAddress = BaseUrl }, NullLogger<MyVedicDayApiClient>.Instance);

    private sealed class RecordingHandler(HttpStatusCode status, string body) : HttpMessageHandler
    {
        public HttpRequestMessage? Request { get; private set; }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Request = request;
            return Task.FromResult(new HttpResponseMessage(status) { Content = new StringContent(body, Encoding.UTF8, "application/json") });
        }
    }

    private sealed class ThrowingHandler : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            throw new HttpRequestException("connection refused");
    }
}
