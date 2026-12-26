using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using MyVedicStar.Authorize.Data.Users;
using MyVedicStar.Authorize.Tests.Integration.Postgres;
using MyVedicStar.Settings.Data;
using MyVedicStar.Shared.Exceptions;
namespace MyVedicStar.Settings.Tests.Integration;

public sealed class SettingsPersistenceTests(PostgresDatabaseFixture database) : IClassFixture<PostgresDatabaseFixture>
{
    private async Task<SettingsDbContext> Context()
    {
        Skip.IfNot(database.IsAvailable, "Set MYVEDICSTAR_TEST_POSTGRES to enable disposable PostgreSQL tests.");
        var db = new SettingsDbContext(new DbContextOptionsBuilder<SettingsDbContext>().UseNpgsql(database.TestConnectionString, b => b.MigrationsHistoryTable("__EFMigrationsHistory", "myvedicstarsettings")).Options);
        await db.Database.MigrateAsync(); return db;
    }
    private async Task<Guid> Account()
    {
        await using var scope = database.Services.CreateAsyncScope();
        return (await scope.ServiceProvider.GetRequiredService<IUserRepository>().UpsertAsync(new(Guid.NewGuid().ToString(), "a@example.com", "First", "Last", "https://test.example"), default)).Id;
    }
    [SkippableFact]
    public async Task SavedLocations_DuplicateIsIdempotentAndDefaultDeletionIsAtomic()
    {
        await using var db = await Context(); var user = await Account(); var repo = new SettingsRepository(db);
        var location = new SavedLocationData(Guid.Empty, user, "Austin", "Texas", "United States", "US", "78701", 30.2672, -97.7431, "America/Chicago");
        var first = await repo.AddAsync(location, default); var duplicate = await repo.AddAsync(location with { City = "AUSTIN" }, default);
        Assert.Equal(first.LocationId, duplicate.LocationId); Assert.Single(await repo.LocationsAsync(user, default));
        var settings = await repo.SaveAsync(user, "telugu", first.LocationId, 0, default);
        Assert.Equal(first.LocationId, settings.DefaultLocationId);
        var deleted = await repo.DeleteAsync(user, first.LocationId, default);
        Assert.Null(deleted.DefaultLocationId); Assert.Equal("telugu", deleted.DefaultTradition); Assert.Empty(await repo.LocationsAsync(user, default));
    }
    [SkippableFact]
    public async Task Read_NoRowReturnsStoredDefaultsAtRevisionZeroWithoutWriting()
    {
        await using var db = await Context(); var user = await Account(); var repo = new SettingsRepository(db);
        var settings = await repo.ReadAsync(user, default);
        Assert.Equal(PreferenceCodes.DefaultChartStyle, settings.ChartStyle); Assert.Equal(PreferenceCodes.DefaultAyanamsa, settings.Ayanamsa);
        Assert.Equal(PreferenceCodes.DefaultDashaSystem, settings.DashaSystem);
        Assert.Equal(0, settings.Revision); Assert.Equal(user, settings.UserId); Assert.Null(settings.DefaultTradition);
        db.ChangeTracker.Clear(); Assert.False(await db.Settings.AsNoTracking().AnyAsync(x => x.UserId == user));
    }
    [SkippableFact]
    public async Task SavedLocations_OtherAccountCannotUseOrDeleteLocation()
    {
        await using var db = await Context(); var owner = await Account(); var stranger = await Account(); var repo = new SettingsRepository(db);
        var location = await repo.AddAsync(new(Guid.Empty, owner, "Austin", null, null, null, null, 30.2672, -97.7431, "America/Chicago"), default);
        await Assert.ThrowsAsync<ResourceNotFoundException>(() => repo.SaveAsync(stranger, "telugu", location.LocationId, 0, default));
        await repo.DeleteAsync(stranger, location.LocationId, default); Assert.Single(await repo.LocationsAsync(owner, default));
    }
    [SkippableFact]
    public async Task KundaliPreferences_RoundTripAndAnOlderClientSaveLeavesThemUnchanged()
    {
        await using var db = await Context(); var user = await Account(); var repo = new SettingsRepository(db);
        await repo.SaveAsync(user, "telugu", null, 0, default, "east-indian", "raman");
        db.ChangeTracker.Clear();
        var stored = await repo.ReadAsync(user, default);
        Assert.Equal("east-indian", stored.ChartStyle); Assert.Equal("raman", stored.Ayanamsa);
        // A client that predates the Kundali preferences sends neither field: they are unchanged, not reset.
        await repo.SaveAsync(user, "tamil", null, stored.Revision, default);
        db.ChangeTracker.Clear();
        var after = await repo.ReadAsync(user, default);
        Assert.Equal("tamil", after.DefaultTradition); Assert.Equal("east-indian", after.ChartStyle); Assert.Equal("raman", after.Ayanamsa);
    }
    [SkippableFact]
    public async Task DashaSystem_DefaultsToVimshottariRoundTripsAndAnOlderClientSaveLeavesItUnchanged()
    {
        await using var db = await Context(); var user = await Account(); var repo = new SettingsRepository(db);
        await repo.EnsureAsync(user, default);
        Assert.Equal("vimshottari", (await repo.ReadAsync(user, default)).DashaSystem);
        await repo.SaveAsync(user, null, null, 0, default, dashaSystem: "yogini");
        db.ChangeTracker.Clear();
        var stored = await repo.ReadAsync(user, default);
        Assert.Equal("yogini", stored.DashaSystem);
        // A client that predates the dasha setting sends chart style and ayanamsa only.
        await repo.SaveAsync(user, "tamil", null, stored.Revision, default, "north-indian", "lahiri");
        db.ChangeTracker.Clear();
        var after = await repo.ReadAsync(user, default);
        Assert.Equal("yogini", after.DashaSystem); Assert.Equal("north-indian", after.ChartStyle);
    }
    [SkippableFact]
    public async Task Settings_StaleRevisionCannotOverwriteNewerDefaults()
    {
        await using var db = await Context(); var user = await Account(); var repo = new SettingsRepository(db);
        await repo.SaveAsync(user, "telugu", null, 0, default);
        await Assert.ThrowsAsync<ValidationException>(() => repo.SaveAsync(user, "tamil", null, 0, default));
        Assert.Equal("telugu", (await repo.ReadAsync(user, default)).DefaultTradition);
    }
    /// <summary>The database itself keeps an account that still has data, so a half-finished deletion can be repeated.</summary>
    [SkippableFact]
    public async Task An_account_goes_only_after_its_settings()
    {
        await using var db = await Context(); var user = await Account(); var stranger = await Account(); var repo = new SettingsRepository(db);
        foreach (var account in new[] { user, stranger })
        {
            var place = await repo.AddAsync(new(Guid.Empty, account, "Austin", null, null, null, null, 30.2672, -97.7431, "America/Chicago"), default);
            await repo.SaveAsync(account, "telugu", place.LocationId, 0, default);
        }
        await using var scope = database.Services.CreateAsyncScope();
        var accounts = scope.ServiceProvider.GetRequiredService<IAccountRepository>();
        await scope.ServiceProvider.GetRequiredService<IUserLoginRepository>().AddAsync(new(user, System.Net.IPAddress.Loopback, "s"), default);

        await Assert.ThrowsAsync<DataAccessException>(() => accounts.DeleteAsync(user, default));
        var signIn = Assert.Single(await accounts.SignInsAsync(user, default)); // Rolled back with the rest.
        Assert.Equal((true, "127.0.0.1"), (signIn.SignedIn, signIn.IpAddress));

        await repo.DeleteAllAsync(user, default);
        await accounts.DeleteAsync(user, default);
        await accounts.DeleteAsync(user, default); // Safe to repeat.
        Assert.Empty(await accounts.SignInsAsync(user, default));
        Assert.Empty(await repo.LocationsAsync(user, default));
        Assert.Single(await repo.LocationsAsync(stranger, default));
    }
}
