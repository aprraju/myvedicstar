using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace MyVedicStar.Settings.Integration;

/// <summary>Checks a saved location's timezone against the one the MyVedicDay API resolves for its coordinates.</summary>
internal sealed class SavedLocationValidator(MyVedicDayApiClient day) : ISavedLocationValidator
{
    public async Task<bool> HasMatchingTimeZoneAsync(double latitude, double longitude, string timeZone, CancellationToken token) =>
        await day.GetTimeZoneAsync(latitude, longitude, token) == timeZone;
}

public static class SettingsIntegrationRegistration
{
    public static IServiceCollection AddSettingsIntegration(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddOptions<MyVedicDayApiOptions>()
            .Bind(configuration.GetSection(MyVedicDayApiOptions.SectionName))
            .ValidateDataAnnotations()
            .Validate(options => options.BaseUrl is { IsAbsoluteUri: true } url && url.AbsolutePath.EndsWith('/'),
                "MyVedicDayApi:BaseUrl must be an absolute URL ending with '/'.")
            .ValidateOnStart();
        services.AddHttpContextAccessor();
        services.AddTransient<ForwardCallerAuthorizationHandler>();
        services.AddHttpClient<MyVedicDayApiClient>((provider, client) =>
            {
                var options = provider.GetRequiredService<IOptions<MyVedicDayApiOptions>>().Value;
                client.BaseAddress = options.BaseUrl;
                client.Timeout = options.Timeout;
            })
            .AddHttpMessageHandler<ForwardCallerAuthorizationHandler>();
        services.AddScoped<ISavedLocationValidator, SavedLocationValidator>();
        services.AddScoped<ITraditionCatalog, DayTraditionCatalog>();
        return services;
    }
}
