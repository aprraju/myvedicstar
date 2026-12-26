using System.Security.Claims;
using MyVedicStar.Authorize.Business;
using MyVedicStar.Settings.Data;

namespace MyVedicStar.Settings.Business;

/// <summary>The settings and saved locations of an account.</summary>
internal sealed class SettingsAccountData(ISettingsRepository repository) : IAccountDataParticipant
{
    public string Name => "settings";

    public async Task<object> ExportAsync(ClaimsPrincipal user, Guid accountId, CancellationToken token)
    {
        var settings = await repository.ReadAsync(accountId, token);
        return new
        {
            settings.DefaultTradition, settings.DefaultLocationId, settings.ChartStyle, settings.Ayanamsa, settings.DashaSystem,
            Locations = (await repository.LocationsAsync(accountId, token)).Select(location => new
            {
                location.LocationId, location.City, location.State, location.Country, location.CountryCode,
                location.PostalCode, location.Latitude, location.Longitude, location.TimeZone,
            }).ToArray(),
        };
    }

    public Task EraseAsync(ClaimsPrincipal user, Guid accountId, CancellationToken token) =>
        repository.DeleteAllAsync(accountId, token);
}
