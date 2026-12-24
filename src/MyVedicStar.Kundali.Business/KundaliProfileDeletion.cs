namespace MyVedicStar.Kundali.Business;

/// <summary>
/// KUN-23: removes everything this module stores for one profile: report documents, report records and every row.
/// </summary>
/// <remarks>
/// Separate from <see cref="IKundaliFacade"/> because profile deletion starts in the module that owns profiles. The
/// facade reads profiles through that module, so calling it from there would be a dependency cycle. The account has
/// already been resolved by the caller and is part of every query, so another account's data is never touched.
/// </remarks>
public interface IKundaliProfileDeletion
{
    /// <summary>Removes the data. Safe to repeat: what is already gone is not an error.</summary>
    /// <returns>The number of aggregates removed; zero means that the profile had no generated Kundali.</returns>
    Task<int> DeleteAsync(Guid accountId, Guid profileId, CancellationToken token);
}

internal sealed class KundaliProfileDeletion(IKundaliRepository repository, IKundaliReportStore reports,
    IKundaliReportDocumentStore documents) : IKundaliProfileDeletion
{
    public async Task<int> DeleteAsync(Guid accountId, Guid profileId, CancellationToken token)
    {
        // Documents first: they carry rendered birth details and must not outlive the profile (KUN-17), and only the
        // records say where they are. A document that cannot be removed fails the deletion rather than orphaning it.
        var records = await reports.ListAsync(accountId, profileId, token) ?? [];
        foreach (var reference in records.Select(report => report.DownloadUrl).OfType<string>())
            await documents.DeleteAsync(reference, token);
        await reports.DeleteForProfileAsync(accountId, profileId, token);
        return await repository.DeleteForProfileAsync(accountId, profileId, token);
    }
}
