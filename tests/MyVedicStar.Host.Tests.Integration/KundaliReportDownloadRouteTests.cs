extern alias SharedHost;

using System.Net;
using System.Net.Http.Headers;
using System.Security.Claims;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using MyVedicStar.Kundali.Business;
using MyVedicStar.Kundali.Shared;
using NSubstitute;
using Xunit;
using HostProgram = SharedHost::Program;

namespace MyVedicStar.Host.Tests.Integration;

/// <summary>
/// KUN-17 download route over the real host: authentication, owner scoping, the lease (410), and the response headers
/// a browser and a proxy act on. The report store, profile reader and document store are replaced with in-memory
/// stand-ins because this host has no database; everything between the HTTP request and those ports is production code.
/// </summary>
public sealed class KundaliReportDownloadRouteTests : IDisposable
{
    private static readonly byte[] Pdf = Encoding.ASCII.GetBytes("%PDF-1.4\n% test document\n%%EOF\n");

    private readonly Guid accountId = Guid.NewGuid();
    private readonly Guid profileId = Guid.NewGuid();
    private readonly Guid reportId = Guid.NewGuid();
    private readonly IKundaliReportStore store = Substitute.For<IKundaliReportStore>();
    private readonly IKundaliReportDocumentStore documents = Substitute.For<IKundaliReportDocumentStore>();
    private readonly SharedHostTests.CombinedFactory factory = new();
    private readonly WebApplicationFactory<HostProgram> host;

    public KundaliReportDownloadRouteTests()
    {
        var profiles = Substitute.For<IKundaliProfileReader>();
        profiles.GetRegisteredAccountIdAsync(Arg.Any<ClaimsPrincipal>(), Arg.Any<CancellationToken>())
            .Returns(accountId);

        store.FindAsync(Arg.Any<Guid>(), Arg.Any<Guid>(), Arg.Any<Guid>(), Arg.Any<CancellationToken>())
            .Returns((KundaliReport?)null);
        store.FindAsync(accountId, profileId, reportId, Arg.Any<CancellationToken>()).Returns(new KundaliReport(
            reportId, profileId, KundaliReportVariants.Short, [KundaliSections.Overview], KundaliReportStatus.Ready, 4,
            DateTimeOffset.UtcNow.AddMinutes(-2), DateTimeOffset.UtcNow.AddMinutes(-1), "kundali-reports/stored.pdf",
            null, []));

        documents.IsAvailable.Returns(true);
        documents.OpenAsync("kundali-reports/stored.pdf", Arg.Any<CancellationToken>())
            .Returns(_ => new KundaliReportDocument(new MemoryStream(Pdf), KundaliReportDocumentFormats.PdfContentType,
                Pdf.Length));

        host = factory.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
        {
            // This host has no database: every DbContext-backed port the facade is built from is replaced.
            services.RemoveAll<IKundaliRepository>();
            services.AddScoped(_ => Substitute.For<IKundaliRepository>());
            services.RemoveAll<IKundaliAlertRepository>();
            services.AddScoped(_ => Substitute.For<IKundaliAlertRepository>());
            services.RemoveAll<IKundaliVarshaphalStore>();
            services.AddScoped(_ => Substitute.For<IKundaliVarshaphalStore>());
            services.RemoveAll<IKundaliResultCache>();
            services.AddScoped(_ => Substitute.For<IKundaliResultCache>());
            services.RemoveAll<IKundaliProfileReader>();
            services.AddScoped(_ => profiles);
            services.RemoveAll<IKundaliReportStore>();
            services.AddScoped(_ => store);
            services.RemoveAll<IKundaliReportDocumentStore>();
            services.AddSingleton(documents);
        }));
    }

    public void Dispose()
    {
        host.Dispose();
        factory.Dispose();
    }

    private HttpClient Client(bool authenticated = true)
    {
        var client = host.CreateClient();
        if (authenticated)
            client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", factory.Token());
        return client;
    }

    private string DownloadPath(Guid report, long? expires) =>
        $"/api/v1/kundali/{profileId}/reports/{report}/download"
        + (expires is null ? string.Empty : $"?expires={expires}");

    private static long InWindow() => DateTimeOffset.UtcNow.AddMinutes(10).ToUnixTimeSeconds();

    [Fact]
    public async Task The_download_url_from_the_report_read_streams_the_pdf_as_a_non_cacheable_attachment()
    {
        using var client = Client();

        // The link a client follows is the one the read publishes - not one it builds.
        using var read = await client.GetAsync($"/api/v1/kundali/{profileId}/reports/{reportId}");
        Assert.Equal(HttpStatusCode.OK, read.StatusCode);
        using var json = JsonDocument.Parse(await read.Content.ReadAsStringAsync());
        var downloadUrl = json.RootElement.GetProperty("downloadUrl").GetString();
        Assert.NotNull(downloadUrl);
        Assert.StartsWith($"/api/v1/kundali/{profileId}/reports/{reportId}/download?expires=", downloadUrl,
            StringComparison.Ordinal);
        Assert.DoesNotContain("kundali-reports/", json.RootElement.GetRawText(), StringComparison.Ordinal);

        using var response = await client.GetAsync(downloadUrl);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("application/pdf", response.Content.Headers.ContentType?.MediaType);
        Assert.Equal("attachment", response.Content.Headers.ContentDisposition?.DispositionType);
        Assert.Equal("kundali-report-short-r4.pdf", response.Content.Headers.ContentDisposition?.FileNameStar
            ?? response.Content.Headers.ContentDisposition?.FileName?.Trim('"'));
        Assert.True(response.Headers.CacheControl?.NoStore == true, $"Cache-Control was '{response.Headers.CacheControl}'.");
        Assert.True(response.Headers.CacheControl?.Private == true, $"Cache-Control was '{response.Headers.CacheControl}'.");
        Assert.Equal(Pdf, await response.Content.ReadAsByteArrayAsync());
    }

    [Fact]
    public async Task An_expired_lease_is_410_problem_details_and_not_cacheable()
    {
        using var client = Client();

        using var response = await client.GetAsync(DownloadPath(reportId,
            DateTimeOffset.UtcNow.AddMinutes(-1).ToUnixTimeSeconds()));

        Assert.Equal(HttpStatusCode.Gone, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
        Assert.True(response.Headers.CacheControl?.NoStore == true);
        await documents.DidNotReceiveWithAnyArgs().OpenAsync(default!, default);
    }

    [Fact]
    public async Task Another_accounts_report_is_404_and_its_document_is_never_opened()
    {
        using var client = Client();

        using var response = await client.GetAsync(DownloadPath(Guid.NewGuid(), InWindow()));

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        await documents.DidNotReceiveWithAnyArgs().OpenAsync(default!, default);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("not-a-number")]
    public async Task A_link_without_a_usable_lease_is_400(string? expires)
    {
        using var client = Client();

        using var response = await client.GetAsync($"/api/v1/kundali/{profileId}/reports/{reportId}/download"
            + (expires is null ? string.Empty : "?expires=" + expires));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task A_lease_this_server_could_not_have_issued_is_400()
    {
        using var client = Client();

        using var response = await client.GetAsync(DownloadPath(reportId,
            DateTimeOffset.UtcNow.AddDays(30).ToUnixTimeSeconds()));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task An_anonymous_download_is_401()
    {
        using var client = Client(authenticated: false);

        using var response = await client.GetAsync(DownloadPath(reportId, InWindow()));

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }
}
