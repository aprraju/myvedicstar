using System.Security.Claims;
using MyVedicStar.Authorize.Business;
using MyVedicStar.Kundali.Business;
using MyVedicStar.VedicProfiles.Business;

namespace MyVedicStar.Kundali.Integration;

/// <summary>
/// What the account chose for its Kundalis. Charts and reports are not exported: they are calculated from the profiles,
/// which are, and can be downloaded as PDF.
/// </summary>
internal sealed class KundaliAccountData(IVedicProfilesFacade profiles, IKundaliFacade kundali,
    IKundaliRepository repository, IKundaliProfileDeletion deletion) : IAccountDataParticipant
{
    public string Name => "kundali";

    public async Task<object> ExportAsync(ClaimsPrincipal user, Guid accountId, CancellationToken token)
    {
        var export = new List<object>();
        foreach (var profile in await profiles.ListAsync(user, token))
        {
            var preferences = await kundali.GetPreferencesAsync(user, profile.Id, token);
            export.Add(new
            {
                ProfileId = profile.Id,
                Preferences = preferences.Revision == 0 ? null : preferences, // Zero: the defaults, never saved.
                Alerts = await kundali.GetAlertsAsync(user, profile.Id, token),
            });
        }
        return export;
    }

    /// <summary>Deleting a profile removes its Kundali. This removes what is left of profiles that no longer exist.</summary>
    public async Task EraseAsync(ClaimsPrincipal user, Guid accountId, CancellationToken token)
    {
        foreach (var profileId in await repository.ProfilesWithDataAsync(accountId, token))
            await deletion.DeleteAsync(accountId, profileId, token);
        await repository.DeleteChangeLogAsync(accountId, token);
    }
}
