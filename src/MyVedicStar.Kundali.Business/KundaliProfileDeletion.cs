namespace MyVedicStar.Kundali.Business;

/// <summary>
/// KUN-23: removes everything this module stores for one profile: report records, report documents and every row.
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
        // Records first: a report that is being made finds its record gone and removes its own document. Then the whole
        // folder, because a record does not always point at its document: a cancelled request or a failed second attempt
        // leaves one behind. The documents carry rendered birth details and must not outlive the profile (KUN-17), so a
        // failure here fails the deletion, and repeating it still finds them.
        await reports.DeleteForProfileAsync(accountId, profileId, token);
        await documents.DeleteFolderAsync(KundaliStoredPdfReportBytes.FolderFor(accountId, profileId), token);
        return await repository.DeleteForProfileAsync(accountId, profileId, token);
    }
}
