namespace MyVedicStar.Settings.Data;

public sealed record SavedLocationData(Guid LocationId, Guid UserId, string? City, string? State, string? Country,
    string? CountryCode, string? PostalCode, double Latitude, double Longitude, string TimeZone);
public sealed record SettingsData(Guid UserId, string? DefaultTradition, Guid? DefaultLocationId, long Revision,
    SavedLocationData? DefaultLocation, string ChartStyle = PreferenceCodes.DefaultChartStyle, string Ayanamsa = PreferenceCodes.DefaultAyanamsa, string DashaSystem = PreferenceCodes.DefaultDashaSystem);
public interface ISettingsRepository
{
    Task<SettingsData> ReadAsync(Guid userId, CancellationToken token);
    Task<SettingsData> SaveAsync(Guid userId, string? tradition, Guid? locationId, long revision, CancellationToken token, string? chartStyle = null, string? ayanamsa = null, string? dashaSystem = null);
    Task EnsureAsync(Guid userId, CancellationToken token);
    Task<IReadOnlyList<SavedLocationData>> LocationsAsync(Guid userId, CancellationToken token);
    Task<SavedLocationData> AddAsync(SavedLocationData location, CancellationToken token);
    Task<SettingsData> DeleteAsync(Guid userId, Guid locationId, CancellationToken token);
    /// <summary>Removes the settings and every saved location of the account.</summary>
    Task DeleteAllAsync(Guid userId, CancellationToken token);
}
