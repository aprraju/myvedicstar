using System.ComponentModel.DataAnnotations;
using System.Diagnostics;
using Microsoft.Extensions.Options;
using MyVedicStar.Authorize.Data.Users;
using MyVedicStar.Kundali.Business;
using MyVedicStar.Settings.Data;
using MyVedicStar.Shared.Exceptions;
using MyVedicStar.VedicProfiles.Business;

namespace MyVedicStar.API.Hosting;

/// <summary>Settings of <see cref="StartupWarmupService"/>. Off by default; deployments turn it on.</summary>
public sealed class WarmupOptions
{
    public const string SectionName = "Warmup";

    public bool Enabled { get; set; }

    /// <summary>Longest time startup waits. Must stay well inside the container's startup probe (about 50 seconds).</summary>
    [Range(typeof(TimeSpan), "00:00:01", "00:00:40")]
    public TimeSpan MaximumWait { get; set; } = TimeSpan.FromSeconds(20);
}

/// <summary>
/// Prepares each module's first database lookup and runs the Kundali warm-up before a new replica accepts requests, so
/// during a deployment the old one keeps answering until the new one is fast. Startup waits at most <see cref="WarmupOptions.MaximumWait"/>, then the work goes on in
/// the background. A failure never stops the API.
/// </summary>
internal sealed partial class StartupWarmupService(IServiceScopeFactory scopes, IOptions<WarmupOptions> options,
    TimeProvider time, ILogger<StartupWarmupService> logger) : IHostedService, IDisposable
{
    private readonly CancellationTokenSource _stopping = new();
    private Task _work = Task.CompletedTask;

    public async Task StartAsync(CancellationToken cancellationToken)
    {
        if (!options.Value.Enabled) return;
        var started = Stopwatch.GetTimestamp();
        _work = Task.Run(RunAsync, CancellationToken.None);
        try
        {
            await _work.WaitAsync(options.Value.MaximumWait, time, cancellationToken);
            LogCompleted(logger, Stopwatch.GetElapsedTime(started).TotalMilliseconds);
        }
        catch (TimeoutException)
        {
            LogContinues(logger, options.Value.MaximumWait);
        }
    }

    public async Task StopAsync(CancellationToken cancellationToken)
    {
        try
        {
            await _stopping.CancelAsync();
        }
        catch (ObjectDisposedException)
        {
            return; // The host can stop a service again after disposing it.
        }

        await _work.WaitAsync(cancellationToken).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
    }

    public void Dispose() => _stopping.Dispose();

    private async Task RunAsync()
    {
        // Lookups for an account that does not exist: they read nothing, but prepare the queries of the first page.
        var token = _stopping.Token;
        var nobody = Guid.Empty;
        await RunAsync("account", services => services.GetRequiredService<IProfileRepository>().ReadAsync("", "", token));
        await RunAsync("settings", services => services.GetRequiredService<ISettingsRepository>().ReadAsync(nobody, token));
        await RunAsync("locations", services => services.GetRequiredService<ISettingsRepository>().LocationsAsync(nobody, token));
        await RunAsync("profiles", services => services.GetRequiredService<IVedicProfileRepository>().ListAsync(nobody, token));
        await RunAsync("profile", services => services.GetRequiredService<IVedicProfileRepository>().GetAsync(nobody, nobody, token));
        await RunAsync("yearly chart", services => services.GetRequiredService<IKundaliVarshaphalStore>().FindAsync(nobody, nobody, 1, 2000, token));
        await RunAsync("kundali", services => services.GetRequiredService<IKundaliWarmup>().RunAsync(token));
    }

    private async Task RunAsync(string step, Func<IServiceProvider, Task> work)
    {
        try
        {
            await using var scope = scopes.CreateAsyncScope();
            await work(scope.ServiceProvider);
        }
        catch (OperationCanceledException) when (_stopping.IsCancellationRequested)
        {
        }
        catch (ResourceNotFoundException)
        {
            // Expected: the account does not exist.
        }
        catch (Exception exception)
        {
            LogFailed(logger, step, exception.GetType().Name);
        }
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Start-up warm-up finished after {DurationMs}ms")]
    private static partial void LogCompleted(ILogger logger, double durationMs);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Start-up warm-up took longer than {MaximumWait}; it continues in the background")]
    private static partial void LogContinues(ILogger logger, TimeSpan maximumWait);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Start-up warm-up of {Step} failed ({ErrorType}); the first request does this work instead")]
    private static partial void LogFailed(ILogger logger, string step, string errorType);
}
