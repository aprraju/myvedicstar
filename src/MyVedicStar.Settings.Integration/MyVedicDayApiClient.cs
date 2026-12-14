using System.Globalization;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;
using MyVedicStar.Shared.Exceptions;

namespace MyVedicStar.Settings.Integration;

/// <summary>
/// Calls the MyVedicDay API for the data Day owns: the tradition list and the timezone at a coordinate. Star used to
/// reference Day's libraries for these; since the repositories split it asks the deployed API instead.
/// </summary>
/// <remarks>
/// Both Day routes require a signed-in caller. Day and Star accept the same app registration as audience, so the
/// signed-in user's bearer token is forwarded unchanged (<see cref="ForwardCallerAuthorizationHandler"/>).
/// </remarks>
internal sealed partial class MyVedicDayApiClient(HttpClient http, ILogger<MyVedicDayApiClient> logger)
{
    internal const string TraditionsUnavailable = "Traditions are temporarily unavailable. Try saving again later.";
    internal const string LocationValidationUnavailable = "Location validation is temporarily unavailable. Try saving again later.";

    public async Task<IReadOnlyList<string>> GetTraditionKeysAsync(CancellationToken token)
    {
        var response = await GetAsync<TraditionsResponse>("api/v1/traditions", TraditionsUnavailable, token);
        return response.Traditions.Select(tradition => tradition.Key).ToArray();
    }

    public async Task<string> GetTimeZoneAsync(double latitude, double longitude, CancellationToken token)
    {
        var path = string.Create(CultureInfo.InvariantCulture, $"api/v1/locations/timezone?latitude={latitude}&longitude={longitude}");
        return (await GetAsync<TimeZoneResponse>(path, LocationValidationUnavailable, token)).TimeZone;
    }

    private async Task<T> GetAsync<T>(string path, string unavailableMessage, CancellationToken token)
    {
        try
        {
            using var response = await http.GetAsync(path, token);
            if (!response.IsSuccessStatusCode)
            {
                LogFailedStatus(logger, path, (int)response.StatusCode);
                throw new IntegrationException(unavailableMessage, $"MyVedicDay API returned {(int)response.StatusCode} for {path}.");
            }
            return await response.Content.ReadFromJsonAsync<T>(token)
                ?? throw new IntegrationException(unavailableMessage, $"MyVedicDay API returned an empty body for {path}.");
        }
        catch (Exception exception) when (exception is HttpRequestException or System.Text.Json.JsonException
                                          || (exception is TaskCanceledException && !token.IsCancellationRequested))
        {
            throw new IntegrationException(unavailableMessage, $"MyVedicDay API call to {path} failed.", exception);
        }
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "MyVedicDay API call {Path} returned {StatusCode}")]
    private static partial void LogFailedStatus(ILogger logger, string path, int statusCode);

    private sealed record TraditionsResponse(IReadOnlyList<TraditionSummary> Traditions);
    private sealed record TraditionSummary(string Key);
    private sealed record TimeZoneResponse(string TimeZone);
}

/// <summary>Copies the incoming request's <c>Authorization</c> header onto calls to the MyVedicDay API.</summary>
internal sealed class ForwardCallerAuthorizationHandler(IHttpContextAccessor accessor) : DelegatingHandler
{
    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        var header = accessor.HttpContext?.Request.Headers.Authorization.ToString();
        if (!string.IsNullOrEmpty(header) && AuthenticationHeaderValue.TryParse(header, out var value))
            request.Headers.Authorization = value;
        return base.SendAsync(request, cancellationToken);
    }
}

internal sealed class DayTraditionCatalog(MyVedicDayApiClient day) : ITraditionCatalog
{
    public Task<IReadOnlyList<string>> GetKeysAsync(CancellationToken token) => day.GetTraditionKeysAsync(token);
}
