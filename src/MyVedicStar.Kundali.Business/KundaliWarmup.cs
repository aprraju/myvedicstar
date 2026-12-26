using System.Security.Claims;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using MyVedicStar.Kundali.Shared;
using MyVedicStar.VedicProfiles.Shared;

namespace MyVedicStar.Kundali.Business;

/// <summary>Runs the main Kundali sections once, so the first visitor after a start does not wait for their code and
/// reference data to load.</summary>
public interface IKundaliWarmup
{
    /// <summary>Reads no account and saves no account data; shared results may enter the cache.
    /// A section that fails is logged and skipped; only cancellation is thrown.</summary>
    Task RunAsync(CancellationToken token);
}

/// <summary>Uses the real sections with a made-up birth in place of a saved profile: no account is read or
/// changed. Transits and rule findings may enter the shared cache, which holds nothing personal.</summary>
internal sealed partial class KundaliWarmup(IServiceProvider services, ILogger<KundaliWarmup> logger) : IKundaliWarmup
{
    private static readonly Guid SampleProfile = new("00000000-0000-0000-0000-000000000001");

    public async Task RunAsync(CancellationToken token)
    {
        var facade = ActivatorUtilities.CreateInstance<KundaliFacade>(services, new SampleBirth(),
            new UnconfiguredAstronomyMetadataReader());
        var nobody = new ClaimsPrincipal();
        await RunAsync("charts", facade.GetChartsAsync(nobody, SampleProfile, 9, token), token);
        await RunAsync("planets", facade.GetPlanetsAsync(nobody, SampleProfile, token), token);
        await RunAsync("dashas", facade.GetDashasAsync(nobody, SampleProfile, "vimshottari", null, token), token);
        await RunAsync("transits", facade.GetTransitsAsync(nobody, SampleProfile, null, null, token), token);
        // Last: with the Rule Engine configured this also opens the connection to it.
        await RunAsync("yogas", facade.GetYogasAsync(nobody, SampleProfile, token), token);
    }

    private async Task RunAsync(string section, Task work, CancellationToken token)
    {
        try
        {
            await work;
        }
        catch (Exception exception) when (!token.IsCancellationRequested)
        {
            LogFailed(logger, section, exception.GetType().Name);
        }
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "Start-up warm-up of the Kundali section {Section} failed ({ErrorType}); the first request does this work instead")]
    private static partial void LogFailed(ILogger logger, string section, string errorType);

    private sealed class SampleBirth : IKundaliProfileReader
    {
        private static readonly TimeOnly Noon = new(12, 0);

        public Task<KundaliProfileDisplay?> GetDisplayAsync(ClaimsPrincipal user, Guid profileId, CancellationToken token) =>
            Task.FromResult<KundaliProfileDisplay?>(new(null, new DateOnly(2000, 1, 1), BirthTimeMode.Known, Noon, Noon,
                Noon, "Sample", 17.385m, 78.4867m, "Asia/Kolkata"));

        public Task<string> GetAyanamsaAsync(ClaimsPrincipal user, CancellationToken token) => Task.FromResult("lahiri");
        public Task<string> GetDashaSystemAsync(ClaimsPrincipal user, CancellationToken token) => Task.FromResult("vimshottari");
        public Task<KundaliInputSnapshot?> GetSnapshotAsync(ClaimsPrincipal user, Guid profileId, CancellationToken token) =>
            Task.FromResult<KundaliInputSnapshot?>(null);

        // No account exists here, so a section that reads or saves account data cannot be warmed up by mistake.
        public Task<Guid> GetRegisteredAccountIdAsync(ClaimsPrincipal user, CancellationToken token) =>
            throw new InvalidOperationException("The warm-up has no account.");
    }
}
