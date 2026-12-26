extern alias SharedHost;

using System.Collections.Concurrent;
using System.Net.Http.Headers;
using System.Security.Claims;
using System.Security.Cryptography;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Protocols;
using Microsoft.IdentityModel.Protocols.OpenIdConnect;
using Microsoft.IdentityModel.Tokens;
using MyVedicStar.ApiProtection.Auth;
using MyVedicStar.Authorize.Business;
using MyVedicStar.Kundali.Business;
using MyVedicStar.Kundali.Shared;
using MyVedicStar.Settings.Business;
using MyVedicStar.Shared.Exceptions;
using MyVedicStar.VedicProfiles.Business;
using MyVedicStar.VedicProfiles.Shared;
using NSubstitute;
using HostProgram = SharedHost::Program;

namespace MyVedicStar.Host.Tests.Integration;

/// <summary>
/// The real Star host with the repository's own rate limits, a throw-away signing key and in-memory stores.
/// No database, email, telemetry, rule engine or network. The stores copy the account filters of the EF stores, so a
/// result here proves application logic, never database behaviour.
/// </summary>
internal sealed class InMemoryStarHost : WebApplicationFactory<HostProgram>
{
    private const string Tenant = "11111111-2222-3333-4444-555555555555";
    private const string Issuer = $"https://{Tenant}.ciamlogin.com/{Tenant}/v2.0";
    private const string Audience = "66666666-7777-8888-9999-000000000000";
    private readonly RsaSecurityKey key = new(RSA.Create(2048)) { KeyId = "in-memory" };

    public ConcurrentDictionary<string, Guid> Accounts { get; } = new();
    public ConcurrentDictionary<Guid, (Guid Account, VedicProfile Profile)> Profiles { get; } = new();
    public ConcurrentDictionary<Guid, (Guid Account, KundaliReport Report)> Reports { get; } = new();
    public ConcurrentDictionary<string, byte[]> Documents { get; } = new();
    public ConcurrentDictionary<(Guid Account, Guid Profile, long Revision, int Year), KundaliVarshaphal> Years { get; } = new();
    public ConcurrentBag<(Guid Account, Guid Profile, KundaliInputSnapshot Snapshot)> Snapshots { get; } = [];
    public ConcurrentDictionary<string, object> Cached { get; } = new();
    public string Ayanamsa { get; set; } = "lahiri";
    public Func<Task>? BeforeSnapshotSave { get; set; }
    public Func<Task>? BeforeYearSave { get; set; }
    public Action<IWebHostBuilder>? Extra { get; init; }

    public Guid AccountOf(ClaimsPrincipal user) => Accounts.GetOrAdd(user.FindFirst("oid")!.Value, _ => Guid.NewGuid());

    public HttpClient ClientFor(string oid, params Claim[] extra)
    {
        var client = CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer",
            new JsonWebTokenHandler().CreateToken(new SecurityTokenDescriptor
            {
                Issuer = Issuer, Audience = Audience, Expires = DateTime.UtcNow.AddMinutes(20),
                Subject = new ClaimsIdentity([new Claim("oid", oid), new Claim("scp", "access_as_user"), .. extra]),
                SigningCredentials = new SigningCredentials(key, SecurityAlgorithms.RsaSha256),
            }));
        return client;
    }

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Development");
        foreach (var (name, value) in new Dictionary<string, string>
        {
            ["Authentication:EntraExternalId:Enabled"] = "true",
            ["Authentication:EntraExternalId:TenantId"] = Tenant,
            ["Authentication:EntraExternalId:TenantDomain"] = $"{Tenant}.ciamlogin.com",
            ["Authentication:EntraExternalId:ClientId"] = Audience,
            ["FeatureFlags:UserPersistence"] = "false",
            ["Database:ConnectionString"] = "Host=127.0.0.1;Port=1;Database=unused;Username=unused;Timeout=1",
            ["Database:ApplyMigrationsOnStartup"] = "false",
            ["EmailSettings:Enabled"] = "false",
            ["Integrations:MicrosoftGraph:Enabled"] = "false",
            ["Caching:L2:Enabled"] = "false",
            ["Warmup:Enabled"] = "false",
            ["RuleEngine:BaseUrl"] = "",
            ["Astronomy:Provider"] = "analytical", // As appsettings.Production.json.
            ["Storage:BlobEndpoint"] = "",
            ["Logging:LogLevel:Default"] = "Error",
            ["Logging:LogLevel:Microsoft.AspNetCore"] = "Error",
            ["Logging:LogLevel:Microsoft.Hosting.Lifetime"] = "Error",
        }) builder.UseSetting(name, value);

        builder.ConfigureTestServices(services =>
        {
            services.PostConfigure<JwtBearerOptions>(ProviderSchemeNames.EntraExternalId, options =>
            {
                var config = new OpenIdConnectConfiguration { Issuer = Issuer };
                config.SigningKeys.Add(key);
                options.Configuration = config;
                options.ConfigurationManager = new StaticConfigurationManager<OpenIdConnectConfiguration>(config);
            });

            var authorize = Substitute.For<IAuthorizeFacade>();
            authorize.GetRegisteredAccountIdAsync(Arg.Any<ClaimsPrincipal>(), Arg.Any<CancellationToken>())
                .Returns(call => AccountOf(call.Arg<ClaimsPrincipal>()));
            Replace(services, authorize);
            var settings = Substitute.For<ISettingsFacade>();
            settings.GetAsync(Arg.Any<ClaimsPrincipal>(), Arg.Any<CancellationToken>())
                .Returns(_ => new UserSettings(null, null, 1, null, Ayanamsa: Ayanamsa));
            Replace(services, settings);
            var accountReader = Substitute.For<IVedicProfileAccountReader>();
            accountReader.GetRegisteredAccountIdAsync(Arg.Any<ClaimsPrincipal>(), Arg.Any<CancellationToken>())
                .Returns(call => AccountOf(call.Arg<ClaimsPrincipal>()));
            Replace(services, accountReader);
            Replace<IVedicProfileRepository>(services, new ProfileStore(this));
            Replace(services, KundaliRepository());
            Replace(services, Substitute.For<IKundaliAlertRepository>());
            Replace<IKundaliVarshaphalStore>(services, new YearStore(this));
            Replace<IKundaliReportStore>(services, new ReportStore(this));
            Replace<IKundaliReportDocumentStore>(services, new DocumentStore(this));
            Replace<IKundaliResultCache>(services, new Cache(this));
        });
        Extra?.Invoke(builder);
    }

    private static void Replace<T>(IServiceCollection services, T instance) where T : class
    {
        services.RemoveAll<T>();
        services.AddSingleton(instance);
    }

    private IKundaliRepository KundaliRepository()
    {
        var repository = Substitute.For<IKundaliRepository>();
        repository.GetAsync(default, default, default, default).ReturnsForAnyArgs((KundaliView?)null);
        repository.GetComparisonAsync(default, default!, default, default, default!, default)
            .ReturnsForAnyArgs((KundaliStoredComparison?)null);
        repository.GetPreferencesAsync(default, default, default).ReturnsForAnyArgs((KundaliPreferences?)null);
        repository.EnsureAggregateWithRevisionAsync(default, default, default!, default!, default)
            .ReturnsForAnyArgs(async call =>
            {
                if (BeforeSnapshotSave is { } wait) await wait();
                Snapshots.Add((call.ArgAt<Guid>(0), call.ArgAt<Guid>(1), call.Arg<KundaliInputSnapshot>()));
                return new KundaliView(new KundaliAggregate(Guid.NewGuid(), call.ArgAt<Guid>(1), null, 1,
                    DateTimeOffset.UtcNow, DateTimeOffset.UtcNow), null);
            });
        repository.DeleteForProfileAsync(default, default, default).ReturnsForAnyArgs(call =>
        {
            var keep = Snapshots.Where(s => s.Account != call.ArgAt<Guid>(0) || s.Profile != call.ArgAt<Guid>(1)).ToArray();
            Snapshots.Clear();
            foreach (var item in keep) Snapshots.Add(item);
            foreach (var year in Years.Keys.Where(k => k.Account == call.ArgAt<Guid>(0) && k.Profile == call.ArgAt<Guid>(1)))
                Years.TryRemove(year, out _);
            return 0;
        });
        return repository;
    }

    private sealed class ProfileStore(InMemoryStarHost host) : IVedicProfileRepository
    {
        public Task<IReadOnlyList<VedicProfileSummary>> ListAsync(Guid account, CancellationToken token) =>
            Task.FromResult<IReadOnlyList<VedicProfileSummary>>(host.Profiles.Values.Where(p => p.Account == account)
                .Select(p => new VedicProfileSummary(p.Profile.Id, p.Profile.Details.Name!, p.Profile.Details.Relationship,
                    p.Profile.Details.CustomRelationship, p.Profile.Revision)).ToArray());

        public Task<VedicProfile?> GetAsync(Guid account, Guid id, CancellationToken token) =>
            Task.FromResult(host.Profiles.TryGetValue(id, out var p) && p.Account == account ? p.Profile : null);

        public Task<VedicProfile> CreateAsync(Guid account, VedicProfileDetails details, CancellationToken token)
        {
            var profile = new VedicProfile(Guid.NewGuid(), details, 1);
            host.Profiles[profile.Id] = (account, profile);
            return Task.FromResult(profile);
        }

        public Task<VedicProfile> ReplaceAsync(Guid account, Guid id, VedicProfileDetails details, long revision,
            CancellationToken token)
        {
            if (!host.Profiles.TryGetValue(id, out var current) || current.Account != account)
                throw new ResourceNotFoundException(VedicProfileErrors.NotFound);
            var next = new VedicProfile(id, details, revision + 1);
            if (current.Profile.Revision != revision || !host.Profiles.TryUpdate(id, (account, next), current))
                throw new VedicProfileConflictException(VedicProfileErrors.StaleRevision);
            return Task.FromResult(next);
        }

        public Task<bool> DeleteAsync(Guid account, Guid id, CancellationToken token) =>
            Task.FromResult(host.Profiles.TryGetValue(id, out var p) && p.Account == account && host.Profiles.TryRemove(id, out _));
    }

    private sealed class YearStore(InMemoryStarHost host) : IKundaliVarshaphalStore
    {
        public Task<KundaliVarshaphal?> FindAsync(Guid account, Guid profile, long revision, int year, CancellationToken token) =>
            Task.FromResult(host.Years.GetValueOrDefault((account, profile, revision, year)));
        public Task<IReadOnlyList<KundaliVarshaphal>> ListAsync(Guid account, Guid profile, long revision, CancellationToken token) =>
            Task.FromResult<IReadOnlyList<KundaliVarshaphal>>([]);
        public async Task<KundaliVarshaphal> SaveAsync(Guid account, Guid profile, KundaliVarshaphal chart, CancellationToken token)
        {
            if (host.BeforeYearSave is { } wait) await wait();
            return host.Years.GetOrAdd((account, profile, chart.SourceRevision, chart.Year), chart);
        }
    }

    private sealed class ReportStore(InMemoryStarHost host) : IKundaliReportStore
    {
        public Task<KundaliReport> EnqueueAsync(Guid account, Guid profile, KundaliReportRequest request, long revision,
            TimeProvider clock, CancellationToken token)
        {
            var existing = host.Reports.Values.FirstOrDefault(r => r.Account == account && r.Report.ProfileId == profile
                && r.Report.Revision == revision).Report;
            // As KundaliReportStore.EnqueueAsync: only an identical, ready request is reused; any other is rendered again.
            if (existing is { Status: KundaliReportStatus.Ready } && existing.Variant == request.Variant
                && existing.Sections.SequenceEqual(request.Sections)) return Task.FromResult(existing);
            var report = new KundaliReport(existing?.ReportId ?? Guid.NewGuid(), profile, request.Variant, request.Sections,
                KundaliReportStatus.Queued, revision, DateTimeOffset.UtcNow, null, existing?.DownloadUrl, null, []);
            host.Reports[report.ReportId] = (account, report);
            return Task.FromResult(report);
        }

        public Task<KundaliReport?> FindAsync(Guid account, Guid profile, Guid report, CancellationToken token) =>
            Task.FromResult(host.Reports.TryGetValue(report, out var r) && r.Account == account
                && r.Report.ProfileId == profile ? r.Report : null);

        public Task<IReadOnlyList<KundaliReport>> ListAsync(Guid account, Guid profile, CancellationToken token) =>
            Task.FromResult<IReadOnlyList<KundaliReport>>([]);

        public Task<KundaliReport> SettleAsync(Guid account, Guid profile, Guid report, string status, string? url,
            DateTimeOffset? expires, IReadOnlyList<KundaliReportFailure> failures, TimeProvider clock, CancellationToken token)
        {
            if (!host.Reports.TryGetValue(report, out var current)) throw new InvalidOperationException("Report disappeared.");
            var settled = current.Report with { Status = status, DownloadUrl = url, Failures = failures, CompletedAtUtc = DateTimeOffset.UtcNow };
            host.Reports[report] = (account, settled);
            return Task.FromResult(settled);
        }

        public Task<int> DeleteForProfileAsync(Guid account, Guid profile, CancellationToken token) =>
            Task.FromResult(host.Reports.Where(r => r.Value.Account == account && r.Value.Report.ProfileId == profile)
                .Count(r => host.Reports.TryRemove(r.Key, out _)));
    }

    private sealed class DocumentStore(InMemoryStarHost host) : IKundaliReportDocumentStore
    {
        public bool IsAvailable => true;
        public Task SaveAsync(string reference, ReadOnlyMemory<byte> content, string contentType, CancellationToken token)
        {
            host.Documents[reference] = content.ToArray();
            return Task.CompletedTask;
        }
        public Task<KundaliReportDocument?> OpenAsync(string reference, CancellationToken token) =>
            Task.FromResult(host.Documents.TryGetValue(reference, out var bytes)
                ? new KundaliReportDocument(new MemoryStream(bytes), KundaliReportDocumentFormats.PdfContentType, bytes.Length) : null);
        public Task DeleteAsync(string reference, CancellationToken token)
        {
            host.Documents.TryRemove(reference, out _);
            return Task.CompletedTask;
        }
        public Task DeleteFolderAsync(string folder, CancellationToken token)
        {
            foreach (var name in host.Documents.Keys.Where(n => n.StartsWith(folder, StringComparison.Ordinal)))
                host.Documents.TryRemove(name, out _);
            return Task.CompletedTask;
        }
    }

    private sealed class Cache(InMemoryStarHost host) : IKundaliResultCache
    {
        public Task<T?> GetAsync<T>(string key, CancellationToken token) where T : class =>
            Task.FromResult(host.Cached.GetValueOrDefault(key) as T);
        public Task SetAsync<T>(string key, T value, DateTimeOffset validUntil, string policy, CancellationToken token) where T : class
        {
            host.Cached[key] = value;
            return Task.CompletedTask;
        }
        public Task RemoveAsync(string key, CancellationToken token)
        {
            host.Cached.TryRemove(key, out _);
            return Task.CompletedTask;
        }
    }
}
