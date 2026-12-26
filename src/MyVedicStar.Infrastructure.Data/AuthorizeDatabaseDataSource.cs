using Azure.Core;
using Azure.Identity;
using MyVedicStar.Authorize.Data.Options;
using Npgsql;

namespace MyVedicStar.Authorize.Data.Persistence;

/// <summary>One shared EF connection pool, with SDK-cached Entra tokens for managed identity.</summary>
internal sealed class AuthorizeDatabaseDataSource : IDisposable
{
    private static readonly TokenRequestContext PostgreSqlTokenRequest = new(["https://ossrdbms-aad.database.windows.net/.default"]);
    internal NpgsqlDataSource Source { get; }
    internal int MinimumConnections { get; }

    public AuthorizeDatabaseDataSource(DatabaseOptions options, TokenCredential? credential = null)
    {
        var builder = new NpgsqlDataSourceBuilder(options.BuildConnectionString()) { Name = "myvedicstar-business" };
        var pool = builder.ConnectionStringBuilder;
        if (pool.MinPoolSize == 0) pool.MinPoolSize = Math.Min(options.MinimumConnections, pool.MaxPoolSize);
        MinimumConnections = pool.Pooling ? pool.MinPoolSize : 0;
        if (options.UseManagedIdentity)
        {
            credential ??= options.ManagedIdentityClientId is { } clientId
                ? new ManagedIdentityCredential(ManagedIdentityId.FromUserAssignedClientId(clientId))
                : new ManagedIdentityCredential(ManagedIdentityId.SystemAssigned);
            var identity = credential;
            builder.UsePasswordProvider(
                _ => identity.GetToken(PostgreSqlTokenRequest, CancellationToken.None).Token,
                async (_, cancellationToken) => (await identity.GetTokenAsync(PostgreSqlTokenRequest, cancellationToken)).Token);
        }
        Source = builder.Build();
    }

    /// <summary>Fills the pool to its minimum. Npgsql keeps that many open but does not open them ahead of use.</summary>
    internal async Task OpenMinimumAsync(CancellationToken cancellationToken)
    {
        // Held together until all are open; otherwise the pool would hand out the same connection again.
        var opening = Enumerable.Range(0, MinimumConnections).Select(_ => Source.OpenConnectionAsync(cancellationToken).AsTask()).ToArray();
        try
        {
            await Task.WhenAll(opening);
        }
        finally
        {
            foreach (var connection in opening.Where(task => task.IsCompletedSuccessfully)) await (await connection).DisposeAsync();
        }
    }

    public void Dispose() => Source.Dispose();
}
