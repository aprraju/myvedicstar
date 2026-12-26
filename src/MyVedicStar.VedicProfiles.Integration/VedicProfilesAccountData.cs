using System.Security.Claims;
using MyVedicStar.Authorize.Business;
using MyVedicStar.Shared.Exceptions;
using MyVedicStar.VedicProfiles.Business;

namespace MyVedicStar.VedicProfiles.Integration;

/// <summary>The Vedic profiles of an account. Each is deleted the ordinary way, so what other modules made from it goes
/// with it.</summary>
internal sealed class VedicProfilesAccountData(IVedicProfilesFacade profiles) : IAccountDataParticipant
{
    public string Name => "vedicProfiles";

    public async Task<object> ExportAsync(ClaimsPrincipal user, Guid accountId, CancellationToken token)
    {
        var export = new List<object>();
        foreach (var profile in await profiles.ListAsync(user, token))
            export.Add(await profiles.GetAsync(user, profile.Id, token));
        return export;
    }

    public async Task EraseAsync(ClaimsPrincipal user, Guid accountId, CancellationToken token)
    {
        foreach (var profile in await profiles.ListAsync(user, token))
        {
            try { await profiles.DeleteAsync(user, profile.Id, token); }
            catch (ResourceNotFoundException) { /* Deleted meanwhile in another window. */ }
        }
    }
}
