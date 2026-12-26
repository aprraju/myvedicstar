namespace MyVedicStar.Authorize.Data.Users;

/// <summary>One sign-in or sign-out of an account.</summary>
public sealed record AccountSignIn(DateTime TimeUtc, bool SignedIn, string? IpAddress);

/// <summary>The account row and its sign-in history, for export and deletion.</summary>
public interface IAccountRepository
{
    Task<IReadOnlyList<AccountSignIn>> SignInsAsync(Guid accountId, CancellationToken token);

    /// <summary>Removes the history and the account together. The database refuses while any module still has rows of
    /// the account, so nothing can be left without an owner.</summary>
    Task DeleteAsync(Guid accountId, CancellationToken token);
}
