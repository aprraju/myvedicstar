using MyVedicStar.Kundali.Shared;

namespace MyVedicStar.Kundali.Business;

/// <summary>
/// api#210 persistence for annual (Varshaphal) charts. Its own file, following the Ports.Interpretation.cs precedent, so
/// Ports.cs stays append-only-by-convention rather than growing every domain's ports into one file.
/// </summary>
/// <remarks>
/// Every method takes the owning account and filters on it in the query. A read for a row the account does not own must
/// be indistinguishable from a read for one that does not exist - the same rule the report store follows, for the same
/// reason: a store that distinguishes them is an existence oracle for other people's profiles.
/// </remarks>
public interface IKundaliVarshaphalStore
{
    /// <summary>The stored annual chart for this profile, source revision and calendar year, or null when none exists
    /// (which includes "exists for someone else").</summary>
    Task<KundaliVarshaphal?> FindAsync(Guid accountId, Guid profileId, long sourceRevision, int year,
        CancellationToken token);

    /// <summary>Every stored annual chart for this profile and source revision, newest year first.</summary>
    Task<IReadOnlyList<KundaliVarshaphal>> ListAsync(Guid accountId, Guid profileId, long sourceRevision,
        CancellationToken token);

    /// <summary>Persists one annual chart, or returns the existing row when one is already stored for the same
    /// (profile, revision, year). Persistence is per year, so a repeat request reads what exists rather than
    /// recomputing - the owner ruling, not an optimisation.</summary>
    Task<KundaliVarshaphal> SaveAsync(Guid accountId, Guid profileId, KundaliVarshaphal chart, CancellationToken token);
}
