using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using MyVedicStar.Authorize.Data.Users;
using MyVedicStar.Authorize.Tests.Integration.Postgres;
using MyVedicStar.Kundali.Data;
using MyVedicStar.Kundali.Shared;
using Xunit;

namespace MyVedicStar.Kundali.Tests.Integration;

/// <summary>
/// api#210 annual-chart persistence against real PostgreSQL: owner isolation, not-owned/not-found indistinguishability,
/// one row per (profile, revision, year), and the DB-enforced closed sets.
/// </summary>
/// <remarks>
/// These properties cannot be proven in memory. An in-memory provider would return a row for a wrong account and leave
/// the predicate untested, and it would not enforce the CHECK constraints that keep <c>withheld</c> distinguishable
/// from <c>not-evaluated</c> at the last line of defence.
/// </remarks>
public sealed class KundaliVarshaphalStoreTests(PostgresDatabaseFixture database)
    : IClassFixture<PostgresDatabaseFixture>
{
    private static readonly DateTimeOffset ReturnInstant =
        new(2026, 4, 12, 6, 15, 0, TimeSpan.Zero);

    private async Task<KundaliDbContext> ContextAsync()
    {
        Skip.IfNot(database.IsAvailable, "Set MYVEDICSTAR_TEST_POSTGRES to enable disposable PostgreSQL tests.");
        var options = new DbContextOptionsBuilder<KundaliDbContext>()
            .UseNpgsql(database.TestConnectionString,
                b => b.MigrationsHistoryTable("__EFMigrationsHistory", KundaliDbContext.Schema))
            .ConfigureWarnings(w => w.Ignore(RelationalEventId.PendingModelChangesWarning))
            .Options;
        var db = new KundaliDbContext(options);
        await db.Database.MigrateAsync();
        return db;
    }

    private async Task<Guid> AccountAsync()
    {
        Skip.IfNot(database.IsAvailable, "Set MYVEDICSTAR_TEST_POSTGRES to enable disposable PostgreSQL tests.");
        await using var scope = database.Services.CreateAsyncScope();
        var user = await scope.ServiceProvider.GetRequiredService<IUserRepository>()
            .UpsertAsync(new(Guid.NewGuid().ToString(), $"v{Guid.NewGuid():N}@example.test", "First", "Last",
                "https://test.example"), default);
        return user.Id;
    }

    private static KundaliVarshaphal Ready(int year, long sourceRevision = 7) => new(
        Guid.Empty, sourceRevision, year, KundaliVarshaphalStatuses.Ready, Reason: null,
        ReturnInstant, NatalSunSiderealLongitude: 22.5, Ayanamsa: "lahiri",
        ComputedAtUtc: DateTimeOffset.UnixEpoch, Id: Guid.Empty);

    [SkippableFact]
    public async Task The_store_cannot_return_another_accounts_annual_chart()
    {
        var owner = await AccountAsync();
        var stranger = await AccountAsync();
        var profile = Guid.NewGuid();

        await using (var context = await ContextAsync())
        {
            var store = new KundaliVarshaphalStore(context, TimeProvider.System);
            await store.SaveAsync(owner, profile, Ready(2026), default);
        }

        await using (var context = await ContextAsync())
        {
            var store = new KundaliVarshaphalStore(context, TimeProvider.System);

            // The owner sees it - or a store returning null for everyone would pass the rest of this test.
            Assert.NotNull(await store.FindAsync(owner, profile, 7, 2026, default));

            // The stranger does not, and gets a null rather than a refusal that would confirm the row exists.
            Assert.Null(await store.FindAsync(stranger, profile, 7, 2026, default));
            Assert.Empty(await store.ListAsync(stranger, profile, 7, default));
        }
    }

    [SkippableFact]
    public async Task A_foreign_row_and_a_missing_row_are_indistinguishable()
    {
        var owner = await AccountAsync();
        var stranger = await AccountAsync();
        var profile = Guid.NewGuid();

        await using (var context = await ContextAsync())
        {
            var store = new KundaliVarshaphalStore(context, TimeProvider.System);
            await store.SaveAsync(owner, profile, Ready(2026), default);
        }

        await using (var context = await ContextAsync())
        {
            var store = new KundaliVarshaphalStore(context, TimeProvider.System);

            // The assertion is that the two results are EQUAL, not merely that both are null. A store that returned,
            // say, an empty record for a foreign year and null for a missing one would pass a double-null check.
            var foreign = await store.FindAsync(stranger, profile, 7, 2026, default);
            var missing = await store.FindAsync(stranger, profile, 7, 1999, default);

            Assert.Null(foreign);
            Assert.Null(missing);
            Assert.Equal(foreign, missing);
        }
    }

    [SkippableFact]
    public async Task One_row_per_year_per_profile_and_revision()
    {
        var account = await AccountAsync();
        var profile = Guid.NewGuid();

        await using var context = await ContextAsync();
        var store = new KundaliVarshaphalStore(context, TimeProvider.System);

        var first = await store.SaveAsync(account, profile, Ready(2026), default);
        var second = await store.SaveAsync(account, profile, Ready(2026), default);
        var nextYear = await store.SaveAsync(account, profile, Ready(2027), default);

        // Same year: the same stored row, not a second answer.
        Assert.Equal(first.Id, second.Id);
        // A different year is a different row - persistence is per year, per the owner ruling.
        Assert.NotEqual(first.Id, nextYear.Id);
        Assert.Equal(2, (await store.ListAsync(account, profile, 7, default)).Count);
    }

    [SkippableFact]
    public async Task A_new_source_revision_gets_its_own_annual_chart()
    {
        var account = await AccountAsync();
        var profile = Guid.NewGuid();

        await using var context = await ContextAsync();
        var store = new KundaliVarshaphalStore(context, TimeProvider.System);

        var atRevision7 = await store.SaveAsync(account, profile, Ready(2026, sourceRevision: 7), default);
        var atRevision8 = await store.SaveAsync(account, profile, Ready(2026, sourceRevision: 8), default);

        // A profile edit produces a new annual chart rather than editing the old one, so an obsolete row is still
        // readable as what was published for that revision.
        Assert.NotEqual(atRevision7.Id, atRevision8.Id);
    }

    [SkippableFact]
    public async Task Only_the_newest_annual_charts_of_a_profile_are_kept()
    {
        var account = await AccountAsync();
        var profile = Guid.NewGuid();
        var other = Guid.NewGuid();

        await using var context = await ContextAsync();
        var store = new KundaliVarshaphalStore(context, TimeProvider.System);
        await store.SaveAsync(account, other, Ready(2000), default);
        for (var i = 0; i < KundaliVarshaphalStore.MaximumYears + 3; i++)
            await store.SaveAsync(account, profile, Ready(2000 + i) with
            {
                ComputedAtUtc = DateTimeOffset.UnixEpoch.AddMinutes(i),
            }, default);

        var kept = await store.ListAsync(account, profile, 7, default);
        Assert.Equal(Enumerable.Range(2003, KundaliVarshaphalStore.MaximumYears).Reverse(), kept.Select(x => x.Year));
        Assert.Single(await store.ListAsync(account, other, 7, default));
    }

    [SkippableFact]
    public async Task The_database_rejects_a_status_or_reason_outside_the_closed_sets()
    {
        var account = await AccountAsync();
        var profile = Guid.NewGuid();

        await using var context = await ContextAsync();
        var store = new KundaliVarshaphalStore(context, TimeProvider.System);

        await Assert.ThrowsAnyAsync<DbUpdateException>(() => store.SaveAsync(account, profile,
            Ready(2026) with { Status = "partially-ready" }, default));

        // A withheld row must carry a reason from the closed set and no instant: the constraint is what keeps
        // "computed but not published" distinguishable from "never assessed" even if a writer skips the business layer.
        await Assert.ThrowsAnyAsync<DbUpdateException>(() => store.SaveAsync(account, profile,
            Ready(2026) with { Status = KundaliVarshaphalStatuses.Withheld, Reason = null,
                ReturnInstantUtc = null }, default));

        // The context belongs to the whole request: a refused row must not be written again by its next save.
        await context.SaveChangesAsync();
        Assert.NotNull(await store.SaveAsync(account, profile, Ready(2026), default));
    }
}
