using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using MyVedicStar.Authorize.Data.Options;
using MyVedicStar.Authorize.Data.Persistence;

namespace MyVedicStar.Authorize.Data.Users;

/// <summary>
/// Clears IP addresses older than <see cref="LoginAuditOptions.IpAddressRetentionDays"/> from the sign-in history,
/// shortly after start and then daily. A failure is logged and the next run tries again; it never stops the API.
/// </summary>
internal sealed partial class LoginAuditRetentionService(IServiceScopeFactory scopes, IOptions<LoginAuditOptions> options,
    TimeProvider clock, ILogger<LoginAuditRetentionService> logger) : BackgroundService
{
    /// <summary>Leaves the first requests after a start alone.</summary>
    private static readonly TimeSpan FirstRunAfter = TimeSpan.FromMinutes(5);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        try
        {
            await Task.Delay(FirstRunAfter, clock, stoppingToken);
            using var timer = new PeriodicTimer(TimeSpan.FromDays(1), clock);
            do
            {
                try
                {
                    await using var scope = scopes.CreateAsyncScope();
                    var cleared = await ClearAsync(scope.ServiceProvider.GetRequiredService<AuthorizeDbContext>(),
                        clock.GetUtcNow().UtcDateTime.AddDays(-options.Value.IpAddressRetentionDays), stoppingToken);
                    LogCleared(logger, cleared, options.Value.IpAddressRetentionDays);
                }
                catch (Exception exception) when (!stoppingToken.IsCancellationRequested)
                {
                    LogFailed(logger, exception);
                }
            } while (await timer.WaitForNextTickAsync(stoppingToken));
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            // The host is stopping.
        }
    }

    internal static Task<int> ClearAsync(AuthorizeDbContext context, DateTime before, CancellationToken token) =>
        context.UserLogins.Where(login => login.LoginTimeUtc < before && login.IpAddress != null)
            .ExecuteUpdateAsync(set => set.SetProperty(login => login.IpAddress, (System.Net.IPAddress?)null), token);

    [LoggerMessage(Level = LogLevel.Information, Message = "Cleared {Count} sign-in IP addresses older than {Days} days")]
    private static partial void LogCleared(ILogger logger, int count, int days);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Clearing old sign-in IP addresses failed; the next run tries again")]
    private static partial void LogFailed(ILogger logger, Exception exception);
}
