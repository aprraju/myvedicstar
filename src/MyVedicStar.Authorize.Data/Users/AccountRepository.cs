using Microsoft.EntityFrameworkCore;
using MyVedicStar.Authorize.Data.Persistence;

namespace MyVedicStar.Authorize.Data.Users;

internal sealed class AccountRepository(AuthorizeDbContext db, IAuthorizeUnitOfWork unitOfWork) : IAccountRepository
{
    public async Task<IReadOnlyList<AccountSignIn>> SignInsAsync(Guid accountId, CancellationToken token) =>
        (await db.UserLogins.AsNoTracking().Where(login => login.UserId == accountId)
            .OrderBy(login => login.LoginTimeUtc).ThenBy(login => login.Id)
            .Select(login => new { login.LoginTimeUtc, login.Type, login.IpAddress }).ToListAsync(token))
        .Select(login => new AccountSignIn(login.LoginTimeUtc, login.Type == 1, login.IpAddress?.ToString())).ToArray();

    public Task DeleteAsync(Guid accountId, CancellationToken token) =>
        unitOfWork.ExecuteInTransactionAsync(async cancellation =>
        {
            await db.UserLogins.Where(login => login.UserId == accountId).ExecuteDeleteAsync(cancellation);
            return await db.Users.Where(user => user.Id == accountId).ExecuteDeleteAsync(cancellation);
        }, token);
}
