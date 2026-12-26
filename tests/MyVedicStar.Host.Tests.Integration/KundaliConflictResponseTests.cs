using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Claims;
using System.Text.Json;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using MyVedicStar.Kundali.Business;
using MyVedicStar.Kundali.Shared;
using NSubstitute;
using NSubstitute.ExceptionExtensions;
using Xunit;

namespace MyVedicStar.Host.Tests.Integration;

/// <summary>A Kundali conflict reaches the caller as the documented 409 with its public message, not as a 500.</summary>
/// <remarks>Only the facade is replaced: routing, sign-in and the central exception mapping are the real ones.</remarks>
public sealed class KundaliConflictResponseTests
{
    private readonly IKundaliFacade facade = Substitute.For<IKundaliFacade>();

    [Fact]
    public async Task Retrying_a_generation_that_did_not_fail_is_a_conflict()
    {
        facade.RetryAsync(Arg.Any<ClaimsPrincipal>(), Arg.Any<Guid>(), Arg.Any<CancellationToken>())
            .ThrowsAsync(new KundaliConflictException(KundaliErrors.NotRetryable));

        await AssertConflict(client => client.PostAsync($"/api/v1/kundali/{Guid.NewGuid()}/retry", null),
            KundaliErrors.NotRetryable);
    }

    [Fact]
    public async Task Saving_preferences_from_an_old_copy_is_a_conflict()
    {
        facade.SavePreferencesAsync(Arg.Any<ClaimsPrincipal>(), Arg.Any<Guid>(), Arg.Any<string>(), Arg.Any<long>(),
            Arg.Any<CancellationToken>()).ThrowsAsync(new KundaliConflictException(KundaliErrors.StalePreferences));

        await AssertConflict(client => client.PutAsJsonAsync($"/api/v1/kundali/{Guid.NewGuid()}/preferences",
            new { chartStyle = "East", revision = 1 }), KundaliErrors.StalePreferences);
    }

    private async Task AssertConflict(Func<HttpClient, Task<HttpResponseMessage>> send, string message)
    {
        using var factory = new SharedHostTests.CombinedFactory();
        using var host = factory.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
        {
            services.RemoveAll<IKundaliFacade>();
            services.AddScoped(_ => facade);
        }));
        using var client = host.CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", factory.Token());

        using var response = await send(client);

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
        var problem = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal(message, problem.GetProperty("detail").GetString());
    }
}
