using System.ComponentModel.DataAnnotations;
using System.Diagnostics;
using Azure;
using Azure.Core;
using Azure.Identity;
using Azure.Storage.Blobs;
using Azure.Storage.Blobs.Models;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using MyVedicStar.Kundali.Business;
using MyVedicStar.Kundali.Shared;
using MyVedicStar.Shared.Exceptions;

namespace MyVedicStar.Kundali.Integration;

/// <summary>
/// KUN-17 report document storage settings. Bound from the platform's existing storage setting plus one module key.
/// </summary>
/// <remarks>
/// <list type="bullet">
/// <item><c>Storage:BlobEndpoint</c> (env <c>Storage__BlobEndpoint</c>) - the account's blob endpoint. Absent means
/// reports are not stored on this host and generation reports <c>renderer-unavailable</c>.</item>
/// <item><c>Kundali:Reports:BlobContainer</c> - the private container; defaults to <c>documents</c>, which the platform
/// storage module creates.</item>
/// <item><c>AZURE_CLIENT_ID</c> - the user-assigned managed identity; without it the default credential chain is used
/// (developer sign-in locally).</item>
/// </list>
/// No key or connection string is accepted: the account is Entra-only.
/// </remarks>
public sealed class KundaliReportStorageOptions : IValidatableObject
{
    /// <summary>The blob service endpoint, e.g. <c>https://account.blob.core.windows.net/</c>.</summary>
    public string? BlobEndpoint { get; set; }

    /// <summary>The private container report documents are written to.</summary>
    public string Container { get; set; } = "documents";

    /// <summary>The user-assigned managed identity client id, when one is used.</summary>
    public string? ManagedIdentityClientId { get; set; }

    /// <summary>Per-attempt network timeout for a storage call.</summary>
    public TimeSpan NetworkTimeout { get; set; } = TimeSpan.FromSeconds(30);

    /// <inheritdoc />
    public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        if (!Uri.TryCreate(BlobEndpoint, UriKind.Absolute, out var endpoint) || endpoint.Scheme != Uri.UriSchemeHttps)
            yield return new ValidationResult("Storage:BlobEndpoint must be an absolute https URL.", [nameof(BlobEndpoint)]);
        if (string.IsNullOrWhiteSpace(Container) || Container.Length is < 3 or > 63)
            yield return new ValidationResult("Kundali:Reports:BlobContainer must be a valid container name.", [nameof(Container)]);
        if (ManagedIdentityClientId is not null && !Guid.TryParse(ManagedIdentityClientId, out _))
            yield return new ValidationResult("AZURE_CLIENT_ID must be a UUID.", [nameof(ManagedIdentityClientId)]);
        if (NetworkTimeout <= TimeSpan.Zero || NetworkTimeout > TimeSpan.FromMinutes(5))
            yield return new ValidationResult("The storage network timeout must be between 0 and 5 minutes.", [nameof(NetworkTimeout)]);
    }
}

/// <summary>
/// Azure Blob Storage adapter for <see cref="IKundaliReportDocumentStore"/>. Managed identity only; the SDK's bounded
/// exponential retry handles transient failures, and every call carries the request's cancellation token.
/// </summary>
/// <remarks>Logs the operation, outcome and duration only. The reference is never logged: it contains account and
/// profile ids, and it is not needed to diagnose a storage failure.</remarks>
internal sealed partial class KundaliReportBlobStore(BlobContainerClient container,
    ILogger<KundaliReportBlobStore> logger) : IKundaliReportDocumentStore
{
    public bool IsAvailable => true;

    public async Task SaveAsync(string reference, ReadOnlyMemory<byte> content, string contentType,
        CancellationToken token)
    {
        var started = Stopwatch.GetTimestamp();
        try
        {
            await container.GetBlobClient(reference).UploadAsync(BinaryData.FromBytes(content), new BlobUploadOptions
            {
                HttpHeaders = new BlobHttpHeaders { ContentType = contentType },
            }, token);
            LogOutcome(logger, "save", "succeeded", Stopwatch.GetElapsedTime(started).TotalMilliseconds);
        }
        catch (RequestFailedException exception)
        {
            LogOutcome(logger, "save", "failed " + exception.Status, Stopwatch.GetElapsedTime(started).TotalMilliseconds);
            throw new IntegrationException("Report document storage is unavailable.", "Blob storage request failed.", exception);
        }
    }

    public async Task<KundaliReportDocument?> OpenAsync(string reference, CancellationToken token)
    {
        var started = Stopwatch.GetTimestamp();
        try
        {
            var response = await container.GetBlobClient(reference).DownloadStreamingAsync(cancellationToken: token);
            LogOutcome(logger, "open", "succeeded", Stopwatch.GetElapsedTime(started).TotalMilliseconds);
            var details = response.Value.Details;
            return new KundaliReportDocument(response.Value.Content,
                string.IsNullOrWhiteSpace(details.ContentType)
                    ? KundaliReportDocumentFormats.PdfContentType
                    : details.ContentType,
                details.ContentLength);
        }
        catch (RequestFailedException exception) when (exception.Status == 404)
        {
            LogOutcome(logger, "open", "not-found", Stopwatch.GetElapsedTime(started).TotalMilliseconds);
            return null;
        }
        catch (RequestFailedException exception)
        {
            LogOutcome(logger, "open", "failed " + exception.Status, Stopwatch.GetElapsedTime(started).TotalMilliseconds);
            throw new IntegrationException("Report document storage is unavailable.", "Blob storage request failed.", exception);
        }
    }

    public async Task DeleteAsync(string reference, CancellationToken token)
    {
        var started = Stopwatch.GetTimestamp();
        try
        {
            await container.GetBlobClient(reference).DeleteIfExistsAsync(DeleteSnapshotsOption.IncludeSnapshots,
                cancellationToken: token);
            LogOutcome(logger, "delete", "succeeded", Stopwatch.GetElapsedTime(started).TotalMilliseconds);
        }
        catch (RequestFailedException exception)
        {
            LogOutcome(logger, "delete", "failed " + exception.Status, Stopwatch.GetElapsedTime(started).TotalMilliseconds);
            throw new IntegrationException("Report document storage is unavailable.", "Blob storage request failed.", exception);
        }
    }

    public async Task DeleteFolderAsync(string folder, CancellationToken token)
    {
        // An empty prefix would match every document of every account.
        if (string.IsNullOrWhiteSpace(folder) || !folder.EndsWith('/'))
            throw new ArgumentException("A folder ends with a slash.", nameof(folder));
        var started = Stopwatch.GetTimestamp();
        try
        {
            await foreach (var blob in container.GetBlobsAsync(BlobTraits.None, BlobStates.None, folder, token))
                await container.GetBlobClient(blob.Name).DeleteIfExistsAsync(DeleteSnapshotsOption.IncludeSnapshots,
                    cancellationToken: token);
            LogOutcome(logger, "delete-folder", "succeeded", Stopwatch.GetElapsedTime(started).TotalMilliseconds);
        }
        catch (RequestFailedException exception)
        {
            LogOutcome(logger, "delete-folder", "failed " + exception.Status, Stopwatch.GetElapsedTime(started).TotalMilliseconds);
            throw new IntegrationException("Report document storage is unavailable.", "Blob storage request failed.", exception);
        }
    }

    [LoggerMessage(Level = LogLevel.Information,
        Message = "Kundali report document {Operation} via azure-blob {Outcome} in {DurationMs:0} ms")]
    private static partial void LogOutcome(ILogger logger, string operation, string outcome, double durationMs);
}

/// <summary>Composition for report document storage.</summary>
public static class KundaliReportDocumentRegistration
{
    /// <summary>
    /// Registers the blob-backed document store when <c>Storage:BlobEndpoint</c> is configured. Without it nothing is
    /// registered and the Business fallback keeps reporting <c>renderer-unavailable</c> - a host with no storage cannot
    /// serve a document, so it must not claim it can produce one.
    /// </summary>
    public static IServiceCollection AddKundaliReportDocuments(this IServiceCollection services,
        IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(configuration);
        if (string.IsNullOrWhiteSpace(configuration["Storage:BlobEndpoint"])) return services;

        services.AddOptions<KundaliReportStorageOptions>()
            .Configure(options =>
            {
                options.BlobEndpoint = configuration["Storage:BlobEndpoint"];
                options.Container = configuration["Kundali:Reports:BlobContainer"] ?? options.Container;
                options.ManagedIdentityClientId = configuration["AZURE_CLIENT_ID"];
            })
            .Validate(options => !options.Validate(new ValidationContext(options)).Any(),
                "Kundali report storage settings are invalid: Storage:BlobEndpoint must be https, the container name valid and AZURE_CLIENT_ID a UUID.")
            .ValidateOnStart();

        services.AddSingleton(provider =>
        {
            var options = provider.GetRequiredService<IOptions<KundaliReportStorageOptions>>().Value;
            TokenCredential credential = options.ManagedIdentityClientId is { } clientId
                ? new ManagedIdentityCredential(ManagedIdentityId.FromUserAssignedClientId(clientId))
                : new DefaultAzureCredential();
            var clientOptions = new BlobClientOptions();
            clientOptions.Retry.NetworkTimeout = options.NetworkTimeout;
            return new BlobServiceClient(new Uri(options.BlobEndpoint!), credential, clientOptions)
                .GetBlobContainerClient(options.Container);
        });

        // Added after the Business fallback, so this registration is the one resolved.
        services.AddSingleton<IKundaliReportDocumentStore, KundaliReportBlobStore>();
        return services;
    }
}
