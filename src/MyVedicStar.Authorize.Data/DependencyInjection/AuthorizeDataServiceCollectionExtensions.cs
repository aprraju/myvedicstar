using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;
using MyVedicStar.Authorize.Data.Options;
using MyVedicStar.Authorize.Data.Persistence;
using MyVedicStar.Authorize.Data.Users;
using MyVedicStar.Shared.Health;

namespace MyVedicStar.Authorize.Data.DependencyInjection;

public static class AuthorizeDataServiceCollectionExtensions
{
    private const string DatabaseHealthCheckName = "authorize-database";

    /// <summary>
    /// Registers the Authorize PostgreSQL context, repositories, unit of work and database readiness check.
    /// </summary>
    public static IServiceCollection AddAuthorizeData(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddOptions<DatabaseOptions>()
            .Bind(configuration.GetSection(DatabaseOptions.SectionName))
            .PostConfigure(options => options.ManagedIdentityClientId ??= configuration["AZURE_CLIENT_ID"])
            .ValidateDataAnnotations()
            .ValidateOnStart();

        services.AddSingleton(provider => new AuthorizeDatabaseDataSource(provider.GetRequiredService<IOptions<DatabaseOptions>>().Value));
        services.AddDbContext<AuthorizeDbContext>((serviceProvider, builder) =>
            AuthorizeDbContextOptionsConfigurator.Configure(
                builder,
                serviceProvider.GetRequiredService<IOptions<DatabaseOptions>>().Value,
                serviceProvider.GetRequiredService<AuthorizeDatabaseDataSource>().Source));

        services.AddScoped<IUserRepository, UserRepository>();
        services.AddScoped<IProfileRepository, ProfileRepository>();
        services.AddScoped<IUserLoginRepository, UserLoginRepository>();
        services.AddScoped<IAccountRepository, AccountRepository>();
        services.AddScoped<IAuthorizeUnitOfWork, AuthorizeUnitOfWork>();

        services.AddHostedService<DatabaseMigrationHostedService>();
        // Registered after migrations, which run to completion first.
        services.AddHostedService<DatabaseWarmupHostedService>();
        services.AddOptions<LoginAuditOptions>().Bind(configuration.GetSection(LoginAuditOptions.SectionName))
            .ValidateDataAnnotations().ValidateOnStart();
        services.TryAddSingleton(TimeProvider.System);
        services.AddHostedService<LoginAuditRetentionService>();

        services.AddHealthChecks()
            .AddCheck<AuthorizeDatabaseHealthCheck>(DatabaseHealthCheckName, tags: [HealthCheckTags.Readiness]);

        return services;
    }
}
