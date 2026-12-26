using System.Security.Claims;
using MyVedicStar.Authorize.Data.Users;

namespace MyVedicStar.Authorize.Business;

/// <summary>
/// A module that keeps data of an account. Authorize owns the account and must not reference the other modules, so its
/// export and deletion are extended by registration.
/// </summary>
public interface IAccountDataParticipant
{
    /// <summary>The name of this module's part in the export.</summary>
    string Name { get; }

    /// <summary>Everything the module keeps for the signed-in account.</summary>
    Task<object> ExportAsync(ClaimsPrincipal user, Guid accountId, CancellationToken token);

    /// <summary>Removes everything the module keeps for the account. Safe to repeat.</summary>
    Task EraseAsync(ClaimsPrincipal user, Guid accountId, CancellationToken token);
}

/// <summary>Lets the signed-in user take their data with them or have it all removed.</summary>
public interface IAccountDataFacade
{
    Task<IReadOnlyDictionary<string, object>> ExportAsync(ClaimsPrincipal user, CancellationToken token);

    /// <summary>Removes the account and everything kept for it. If it fails half-way the account is still there, and
    /// repeating it finishes the work.</summary>
    Task DeleteAsync(ClaimsPrincipal user, CancellationToken token);
}

internal sealed class AccountDataFacade(IAuthorizeFacade authorize, IAccountRepository accounts,
    IEnumerable<IAccountDataParticipant> participants) : IAccountDataFacade
{
    public async Task<IReadOnlyDictionary<string, object>> ExportAsync(ClaimsPrincipal user, CancellationToken token)
    {
        var account = await authorize.GetProfileAsync(user, token);
        var export = new Dictionary<string, object>(StringComparer.Ordinal)
        {
            ["account"] = account,
            ["signIns"] = await accounts.SignInsAsync(account.Id, token),
        };
        foreach (var participant in participants)
            export[participant.Name] = await participant.ExportAsync(user, account.Id, token);
        return export;
    }

    public async Task DeleteAsync(ClaimsPrincipal user, CancellationToken token)
    {
        var accountId = await authorize.GetRegisteredAccountIdAsync(user, token);
        foreach (var participant in participants)
            await participant.EraseAsync(user, accountId, token);
        await accounts.DeleteAsync(accountId, token);
    }
}
