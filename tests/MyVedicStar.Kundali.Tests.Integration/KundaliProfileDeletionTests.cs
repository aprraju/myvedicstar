using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using MyVedicStar.Authorize.Data.Users;
using MyVedicStar.Authorize.Tests.Integration.Postgres;
using MyVedicStar.Kundali.Data;
using MyVedicStar.Kundali.Shared;
using MyVedicStar.VedicProfiles.Shared;

namespace MyVedicStar.Kundali.Tests.Integration;

/// <summary>
/// KUN-23 against real PostgreSQL: deleting a profile's data works on a context that retries, as the host configures
/// it, and removes every row of that profile and no other row.
/// </summary>
/// <remarks>The other test classes use a context without retries. Deletion worked there and failed on every request in
/// the host, because a retrying context refuses a transaction that is opened outside its execution strategy.</remarks>
public sealed class KundaliProfileDeletionTests(PostgresDatabaseFixture database) : IClassFixture<PostgresDatabaseFixture>
{
    private static readonly DateTimeOffset Now = new(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);

    private async Task<KundaliDbContext> ContextAsync()
    {
        Skip.IfNot(database.IsAvailable, "Set MYVEDICSTAR_TEST_POSTGRES to enable disposable PostgreSQL tests.");
        var db = new KundaliDbContext(new DbContextOptionsBuilder<KundaliDbContext>()
            .UseNpgsql(database.TestConnectionString, b => b
                .MigrationsHistoryTable("__EFMigrationsHistory", KundaliDbContext.Schema)
                .EnableRetryOnFailure(3))
            .ConfigureWarnings(w => w.Ignore(RelationalEventId.PendingModelChangesWarning))
            .Options);
        await db.Database.MigrateAsync();
        return db;
    }

    private async Task<Guid> AccountAsync()
    {
        Skip.IfNot(database.IsAvailable, "Set MYVEDICSTAR_TEST_POSTGRES to enable disposable PostgreSQL tests.");
        await using var scope = database.Services.CreateAsyncScope();
        var user = await scope.ServiceProvider.GetRequiredService<IUserRepository>()
            .UpsertAsync(new(Guid.NewGuid().ToString(), $"d{Guid.NewGuid():N}@example.com", "First", "Last",
                "https://test.example"), default);
        return user.Id;
    }

    /// <summary>One row in every table that the repository's delete owns, without the comparisons.</summary>
    private static async Task SeedAsync(Guid account, Guid profile, KundaliDbContext db)
    {
        var aggregate = Guid.NewGuid();
        var revision = Guid.NewGuid();
        db.Aggregates.Add(new() { Id = aggregate, UserId = account, ProfileId = profile, ActiveRevisionId = null, Revision = 1, ProfileRevision = 1, CreatedAtUtc = Now, UpdatedAtUtc = Now });
        await db.SaveChangesAsync();
        db.Revisions.Add(new() { Id = revision, AggregateId = aggregate, UserId = account, ProfileId = profile, Revision = 1, ProfileRevision = 1, InputSnapshotHash = "hash", EngineVersion = "e", EphemerisVersion = "e", RuleSetVersion = "r", TimezoneDataVersion = "t", Ayanamsa = "Lahiri", CreatedAtUtc = Now, UpdatedAtUtc = Now });
        await db.SaveChangesAsync();
        db.InputSnapshots.Add(new() { Id = Guid.NewGuid(), UserId = account, ProfileId = profile, RevisionId = revision, InputSnapshotHash = "hash", DateOfBirth = new(1990, 4, 12), BirthTimeMode = BirthTimeMode.Known, BirthTime = new(6, 15), BirthTimeFrom = new(6, 15), BirthTimeTo = new(6, 15), Latitude = 17.385m, Longitude = 78.4867m, TimezoneId = "Asia/Kolkata", ProfileRevision = 1, CreatedAtUtc = Now });
        db.Preferences.Add(new() { Id = Guid.NewGuid(), UserId = account, ProfileId = profile, ChartStyle = "South", Revision = 1, UpdatedAtUtc = Now });
        db.AlertPreferences.Add(new() { Id = Guid.NewGuid(), UserId = account, ProfileId = profile, EventType = "saturn-ingress", Channel = "email", ConsentedAtUtc = Now, UpdatedAtUtc = Now });
        db.Varshaphal.Add(new() { Id = Guid.NewGuid(), UserId = account, ProfileId = profile, SourceRevision = 1, Year = 2026, Status = KundaliVarshaphalStatuses.Ready, ReturnInstantUtc = Now, ComputedAtUtc = Now });
        db.Interpretations.Add(new() { Id = Guid.NewGuid(), UserId = account, ProfileId = profile, RevisionId = revision, SourceRevision = 1, Domain = "career", Locale = "en", Status = KundaliInterpretationStatuses.Ready, Text = "A career text.", CreatedAtUtc = Now });
        await db.SaveChangesAsync();
    }

    private static async Task CompareAsync(Guid account, Guid lower, Guid higher, KundaliDbContext db)
    {
        db.Comparisons.Add(new() { Id = Guid.NewGuid(), UserId = account, PairKey = $"{lower:N}{higher:N}", ProfileAId = lower, ProfileBId = higher, RevisionA = 1, RevisionB = 1, RulesVersion = "r", PayloadJson = "{}", CreatedAtUtc = Now });
        await db.SaveChangesAsync();
    }

    /// <summary>Rows of one profile per table, in the order of <see cref="SeedAsync"/>.</summary>
    private static async Task<int[]> CountAsync(Guid account, Guid profile, KundaliDbContext db) =>
    [
        await db.Aggregates.CountAsync(x => x.UserId == account && x.ProfileId == profile),
        await db.Revisions.CountAsync(x => x.UserId == account && x.ProfileId == profile),
        await db.InputSnapshots.CountAsync(x => x.UserId == account && x.ProfileId == profile),
        await db.Preferences.CountAsync(x => x.UserId == account && x.ProfileId == profile),
        await db.AlertPreferences.CountAsync(x => x.UserId == account && x.ProfileId == profile),
        await db.Varshaphal.CountAsync(x => x.UserId == account && x.ProfileId == profile),
        await db.Interpretations.CountAsync(x => x.UserId == account && x.ProfileId == profile),
    ];

    [SkippableFact]
    public async Task Every_row_of_the_profile_goes_and_nothing_else_does()
    {
        var owner = await AccountAsync();
        var stranger = await AccountAsync();
        // Fixed order, so that the deleted profile is once the lower and once the higher side of a pair.
        var low = Guid.Parse("10000000-0000-4000-8000-000000000001");
        var deleted = Guid.Parse("50000000-0000-4000-8000-000000000001");
        var high = Guid.Parse("90000000-0000-4000-8000-000000000001");

        await using (var db = await ContextAsync())
        {
            await SeedAsync(owner, deleted, db);
            await SeedAsync(owner, high, db);
            // The same profile id under another account: only the account tells the two apart.
            await SeedAsync(stranger, deleted, db);
            await CompareAsync(owner, low, deleted, db);
            await CompareAsync(owner, deleted, high, db);
            await CompareAsync(owner, low, high, db);
            await CompareAsync(stranger, low, deleted, db);
        }

        await using (var db = await ContextAsync())
        {
            var repository = new KundaliRepository(db, TimeProvider.System);
            Assert.Equal(1, await repository.DeleteForProfileAsync(owner, deleted, default));
            // A repeated deletion finds nothing and succeeds.
            Assert.Equal(0, await repository.DeleteForProfileAsync(owner, deleted, default));
        }

        await using var check = await ContextAsync();
        Assert.All(await CountAsync(owner, deleted, check), count => Assert.Equal(0, count));
        Assert.All(await CountAsync(owner, high, check), count => Assert.Equal(1, count));
        Assert.All(await CountAsync(stranger, deleted, check), count => Assert.Equal(1, count));
        var kept = Assert.Single(await check.Comparisons.Where(x => x.UserId == owner).ToListAsync());
        Assert.Equal((low, high), (kept.ProfileAId, kept.ProfileBId));
        Assert.Equal(1, await check.Comparisons.CountAsync(x => x.UserId == stranger));
    }

    /// <summary>Profiles that were deleted before their data was: what is left of them must not keep the account.</summary>
    [SkippableFact]
    public async Task Everything_left_of_an_account_is_found_and_removed()
    {
        var owner = await AccountAsync();
        var stranger = await AccountAsync();
        // Fixed, because a pair of profiles is stored in sorted order.
        var first = Guid.Parse("10000000-0000-4000-8000-000000000002");
        var compared = Guid.Parse("50000000-0000-4000-8000-000000000002");
        var (second, logged) = (Guid.NewGuid(), Guid.NewGuid());
        await using (var db = await ContextAsync())
        {
            await SeedAsync(owner, first, db);
            await SeedAsync(stranger, second, db);
            await CompareAsync(owner, first, compared, db);
            foreach (var account in new[] { owner, stranger })
                db.ProfileInvalidations.Add(new() { Id = Guid.NewGuid(), UserId = account, ProfileId = logged, OldRevision = 1, NewRevision = 2, ChangeKind = "display", PublishedAtUtc = Now });
            await db.SaveChangesAsync();
        }

        await using (var db = await ContextAsync())
        {
            var repository = new KundaliRepository(db, TimeProvider.System);
            var found = await repository.ProfilesWithDataAsync(owner, default);
            Assert.Equal(new[] { first, compared }.Order(), found.Order());
            foreach (var profile in found) await repository.DeleteForProfileAsync(owner, profile, default);
            await repository.DeleteChangeLogAsync(owner, default);
            Assert.Empty(await repository.ProfilesWithDataAsync(owner, default));
        }

        await using var check = await ContextAsync();
        Assert.Equal(0, await check.ProfileInvalidations.CountAsync(x => x.UserId == owner));
        Assert.Equal(1, await check.ProfileInvalidations.CountAsync(x => x.UserId == stranger));
        Assert.All(await CountAsync(stranger, second, check), count => Assert.Equal(1, count));
    }
}
