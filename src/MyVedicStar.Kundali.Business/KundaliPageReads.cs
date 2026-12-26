using System.Collections.Concurrent;
using System.Security.Claims;
using Microsoft.Extensions.DependencyInjection;
using MyVedicStar.Kundali.Shared;

namespace MyVedicStar.Kundali.Business;

/// <summary>The Kundali sections for one request that reads several of them. They are the same sections with the same
/// ownership checks; only the profile and settings behind them are read once instead of once per section.</summary>
/// <remarks>A later section may show the profile as it was for the first one. That is why a section that saves its result
/// must come from <see cref="SavingSections"/>: old birth details must never be saved under a newer revision.</remarks>
public interface IKundaliPageReads
{
    IKundaliFacade Sections { get; }

    /// <summary>The ordinary sections, which read everything themselves: for the overview and varshaphal.</summary>
    IKundaliFacade SavingSections { get; }

    IKundaliDetailsFacade Details { get; }
    IKundaliSystemsFacade Systems { get; }
}

/// <summary>Scoped, so what it remembers never outlives the request or reaches another account.</summary>
internal sealed class KundaliPageReads : IKundaliPageReads
{
    public KundaliPageReads(IServiceProvider services, IKundaliProfileReader profiles,
        IKundaliAstronomyMetadataReader metadata, IKundaliFacade savingSections)
    {
        SavingSections = savingSections;
        var profilesOnce = new ProfilesOnce(profiles);
        var metadataOnce = new MetadataOnce(metadata);
        Details = ActivatorUtilities.CreateInstance<KundaliDetailsFacade>(services, profilesOnce, metadataOnce);
        Systems = ActivatorUtilities.CreateInstance<KundaliSystemsFacade>(services, profilesOnce, metadataOnce);
        Sections = ActivatorUtilities.CreateInstance<KundaliFacade>(services, profilesOnce, metadataOnce, Details, Systems);
    }

    public IKundaliFacade Sections { get; }
    public IKundaliFacade SavingSections { get; }
    public IKundaliDetailsFacade Details { get; }
    public IKundaliSystemsFacade Systems { get; }

    private sealed class Once
    {
        private readonly ConcurrentDictionary<(ClaimsPrincipal User, Guid Profile, string Read), Task> _reads = new();

        // A failed read is remembered too: the other sections would only wait for the same failure again.
        public Task<T> Get<T>(ClaimsPrincipal user, Guid profile, string read, Func<Task<T>> start) =>
            (Task<T>)_reads.GetOrAdd((user, profile, read), _ => start());
    }

    private sealed class ProfilesOnce(IKundaliProfileReader inner) : IKundaliProfileReader
    {
        private readonly Once _once = new();

        public Task<Guid> GetRegisteredAccountIdAsync(ClaimsPrincipal user, CancellationToken token) =>
            _once.Get(user, Guid.Empty, "account", () => inner.GetRegisteredAccountIdAsync(user, token));

        public Task<KundaliInputSnapshot?> GetSnapshotAsync(ClaimsPrincipal user, Guid profileId, CancellationToken token) =>
            inner.GetSnapshotAsync(user, profileId, token);

        public Task<KundaliProfileDisplay?> GetDisplayAsync(ClaimsPrincipal user, Guid profileId, CancellationToken token) =>
            _once.Get(user, profileId, "display", () => inner.GetDisplayAsync(user, profileId, token));

        public Task<string> GetAyanamsaAsync(ClaimsPrincipal user, CancellationToken token) =>
            _once.Get(user, Guid.Empty, "ayanamsa", () => inner.GetAyanamsaAsync(user, token));

        public Task<string> GetDashaSystemAsync(ClaimsPrincipal user, CancellationToken token) =>
            _once.Get(user, Guid.Empty, "dasha-system", () => inner.GetDashaSystemAsync(user, token));
    }

    private sealed class MetadataOnce(IKundaliAstronomyMetadataReader inner) : IKundaliAstronomyMetadataReader
    {
        private readonly Once _once = new();

        public Task<KundaliAstronomyMetadata> GetAsync(ClaimsPrincipal user, CancellationToken token) =>
            _once.Get(user, Guid.Empty, "metadata", () => inner.GetAsync(user, token));
    }
}
