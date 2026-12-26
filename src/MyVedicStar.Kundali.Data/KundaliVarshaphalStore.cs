using Microsoft.EntityFrameworkCore;
using MyVedicStar.Kundali.Business;
using MyVedicStar.Kundali.Shared;

namespace MyVedicStar.Kundali.Data;

/// <summary>
/// api#210 annual-chart persistence. Every query filters on the owning account, so another account's row is not refused
/// after being read - it is never read.
/// </summary>
/// <remarks>
/// <b>Not-owned and not-found are one query.</b> A "find by id, then compare the owner" implementation does strictly
/// more work for someone else's row than for a nonexistent one, which makes the caller an existence oracle under
/// timing. Filtering on <c>UserId</c> in the WHERE clause makes the two cases identical down to the plan, which is why
/// the test can assert the two results are equal rather than merely both null.
/// </remarks>
internal sealed class KundaliVarshaphalStore(KundaliDbContext context, TimeProvider clock) : IKundaliVarshaphalStore
{
    private const string UniqueViolation = "23505";

    /// <summary>
    /// Annual charts kept per profile, the newest ones. A stored chart only saves finding the return again, so a
    /// dropped year is still answered.
    /// </summary>
    internal const int MaximumYears = 20;

    public async Task<KundaliVarshaphal?> FindAsync(Guid accountId, Guid profileId, long sourceRevision, int year,
        CancellationToken token)
    {
        var entity = await context.Varshaphal.AsNoTracking()
            .FirstOrDefaultAsync(x => x.UserId == accountId && x.ProfileId == profileId
                && x.SourceRevision == sourceRevision && x.Year == year, token);

        return entity is null ? null : ToContract(entity);
    }

    public async Task<IReadOnlyList<KundaliVarshaphal>> ListAsync(Guid accountId, Guid profileId,
        long sourceRevision, CancellationToken token) =>
        (await context.Varshaphal.AsNoTracking()
            .Where(x => x.UserId == accountId && x.ProfileId == profileId && x.SourceRevision == sourceRevision)
            .OrderByDescending(x => x.Year)
            .ToListAsync(token))
        .Select(ToContract)
        .ToArray();

    public async Task<KundaliVarshaphal> SaveAsync(Guid accountId, Guid profileId, KundaliVarshaphal chart,
        CancellationToken token)
    {
        ArgumentNullException.ThrowIfNull(chart);

        // One stored annual chart per (profile, revision, year): a repeat request reads what exists rather than
        // recomputing or producing a second answer for the same year.
        var existing = await context.Varshaphal.AsNoTracking()
            .FirstOrDefaultAsync(x => x.UserId == accountId && x.ProfileId == profileId
                && x.SourceRevision == chart.SourceRevision && x.Year == chart.Year, token);
        if (existing is not null) return ToContract(existing);

        await context.Varshaphal.Where(x => x.UserId == accountId && x.ProfileId == profileId)
            .OrderByDescending(x => x.ComputedAtUtc).ThenBy(x => x.Id).Skip(MaximumYears - 1)
            .ExecuteDeleteAsync(token);

        var entity = new KundaliVarshaphalEntity
        {
            Id = chart.Id == Guid.Empty ? Guid.NewGuid() : chart.Id,
            UserId = accountId,
            ProfileId = profileId,
            SourceRevision = chart.SourceRevision,
            Year = chart.Year,
            Status = chart.Status,
            Reason = chart.Reason,
            ReturnInstantUtc = chart.ReturnInstantUtc,
            NatalSunSiderealLongitude = chart.NatalSunSiderealLongitude,
            Ayanamsa = chart.Ayanamsa,
            ComputedAtUtc = chart.ComputedAtUtc == default ? clock.GetUtcNow() : chart.ComputedAtUtc
        };

        context.Varshaphal.Add(entity);
        try
        {
            await context.SaveChangesAsync(token);
        }
        catch (DbUpdateException exception) when (IsUniqueViolation(exception))
        {
            // Lost a race with a concurrent request for the same year. Detach and return the winner rather than
            // surfacing a conflict the caller cannot act on.
            context.Entry(entity).State = EntityState.Detached;
            var winner = await context.Varshaphal.AsNoTracking()
                .FirstOrDefaultAsync(x => x.UserId == accountId && x.ProfileId == profileId
                    && x.SourceRevision == chart.SourceRevision && x.Year == chart.Year, token)
                ?? throw new InvalidOperationException(
                    "A unique violation was raised but the existing annual chart could not be read back.", exception);
            return ToContract(winner);
        }
        catch
        {
            // The context is shared by the whole request. A row left tracked here would be written again by the next
            // save, so a failed annual chart would also fail the report that only wanted to print it.
            context.Entry(entity).State = EntityState.Detached;
            throw;
        }

        return ToContract(entity);
    }

    private static bool IsUniqueViolation(DbUpdateException exception) =>
        exception.InnerException is Npgsql.PostgresException { SqlState: UniqueViolation };

    private static KundaliVarshaphal ToContract(KundaliVarshaphalEntity entity) => new(
        entity.ProfileId,
        entity.SourceRevision,
        entity.Year,
        entity.Status,
        entity.Reason,
        entity.ReturnInstantUtc,
        entity.NatalSunSiderealLongitude,
        entity.Ayanamsa,
        entity.ComputedAtUtc,
        entity.Id);
}
