using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using MyVedicStar.VedicProfiles.Shared;
using Microsoft.AspNetCore.Hosting;
using Xunit;

namespace MyVedicStar.Host.Tests.Integration;

/// <summary>One signed-in user must not be able to take the processor or fill the database for everyone, with the
/// repository's own limits.</summary>
public sealed class RequestCostTests
{
    private const int ExpensiveLimit = 20;

    private static readonly string[] Sections = ["overview", "charts"];

    private static async Task<Guid> Create(HttpClient client)
    {
        using var response = await client.PostAsJsonAsync("/api/v1/vedic-profiles", Body());
        Assert.True(response.StatusCode == HttpStatusCode.Created, await response.Content.ReadAsStringAsync());
        return (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();
    }

    private static object Body() => new
    {
        name = "Test Person", dateOfBirth = "1990-05-06", birthTimeMode = "Known", birthTime = "10:20:30",
        birthTimeFrom = "10:20:30", birthTimeTo = "10:20:30", locationName = "Hyderabad", latitude = 17.38,
        longitude = 78.48, timezoneId = "Asia/Kolkata", gender = "Other", relationship = "Son",
    };

    [Fact]
    public async Task Reports_and_dated_sections_share_the_expensive_limit_and_ordinary_pages_do_not()
    {
        using var host = new InMemoryStarHost();
        using var client = host.ClientFor("heavy");
        var id = await Create(client);
        var section = $"/api/v1/kundali/{id}/sections/";

        var answers = new List<HttpStatusCode>();
        for (var i = 0; i < ExpensiveLimit; i++)
            answers.Add((i % 4) switch
            {
                0 => (await client.PostAsJsonAsync($"/api/v1/kundali/{id}/reports", new { variant = "detailed", sections = Sections[..(1 + i / 4 % 2)] })).StatusCode,
                1 => (await client.GetAsync($"{section}transits?at={2000 + i}-01-01T00:00:00Z")).StatusCode,
                2 => (await client.GetAsync($"{section}gochar?AT={2000 + i}-01-01T00:00:00Z")).StatusCode,
                _ => (await client.GetAsync($"{section}varshaphal?year={2000 + i}")).StatusCode,
            });
        Assert.DoesNotContain(answers, status => status is not (HttpStatusCode.OK or HttpStatusCode.Accepted));

        foreach (var path in new[] { "transits?at=2030-01-01T00:00:00Z", "gochar?at=2030-01-01T00:00:00Z", "varshaphal?year=2030" })
            Assert.Equal(HttpStatusCode.TooManyRequests, (await client.GetAsync(section + path)).StatusCode);
        Assert.Equal(HttpStatusCode.TooManyRequests, (await client.PostAsJsonAsync($"/api/v1/kundali/{id}/reports",
            new { variant = "detailed", sections = Sections })).StatusCode);
        Assert.Equal(HttpStatusCode.TooManyRequests, (await client.GetAsync($"/api/v1/kundali/comparisons/{id}/{Guid.NewGuid()}")).StatusCode);

        // The Kundali page of the same user keeps working, as does everything of another user.
        foreach (var path in new[] { "transits", "gochar", "varshaphal", "planets" })
            Assert.Equal(HttpStatusCode.OK, (await client.GetAsync(section + path)).StatusCode);
        using var other = host.ClientFor("other");
        var theirs = await Create(other);
        Assert.Equal(HttpStatusCode.OK, (await other.GetAsync($"/api/v1/kundali/{theirs}/sections/varshaphal?year=2030")).StatusCode);
    }

    [Fact]
    public async Task Heavy_requests_at_once_beyond_the_running_and_waiting_ones_are_refused()
    {
        using var host = new InMemoryStarHost();
        using var client = host.ClientFor("burst");
        var id = await Create(client);
        var running = 0;
        var most = 0;
        var gate = new TaskCompletionSource();
        host.BeforeYearSave = async () =>
        {
            var now = Interlocked.Increment(ref running);
            InterlockedMax(ref most, now);
            await gate.Task;
            Interlocked.Decrement(ref running);
        };

        var requests = Enumerable.Range(0, 15)
            .Select(i => client.GetAsync($"/api/v1/kundali/{id}/sections/varshaphal?year={2000 + i}")).ToArray();
        // 2 run and 8 wait, so 5 are refused while those are still there.
        while (requests.Count(r => r.IsCompleted) < 5 || Volatile.Read(ref running) < 2) await Task.Delay(20);
        gate.SetResult();
        var answers = await Task.WhenAll(requests).WaitAsync(TimeSpan.FromMinutes(1));

        Assert.Equal(2, most);
        Assert.Equal(5, answers.Count(r => r.StatusCode == HttpStatusCode.TooManyRequests));
        Assert.Equal(10, answers.Count(r => r.StatusCode == HttpStatusCode.OK));
    }

    [Fact]
    public async Task An_account_cannot_store_profiles_without_end()
    {
        using var host = new InMemoryStarHost();
        using var client = host.ClientFor("hoarder");
        for (var i = 0; i < VedicProfileErrors.MaximumProfiles; i++) await Create(client);

        using var refused = await client.PostAsJsonAsync("/api/v1/vedic-profiles", Body());

        Assert.Equal(HttpStatusCode.Conflict, refused.StatusCode);
        Assert.Contains("at most 100", await refused.Content.ReadAsStringAsync(), StringComparison.Ordinal);
        Assert.Equal(VedicProfileErrors.MaximumProfiles, host.Profiles.Count);
    }

    [Theory]
    [InlineData("/openapi/v1.json")]
    [InlineData("/swagger/index.html")]
    public async Task The_api_document_is_hidden_when_it_is_not_published(string path)
    {
        using var published = new InMemoryStarHost();
        Assert.Equal(HttpStatusCode.OK, (await published.CreateClient().GetAsync(path)).StatusCode);

        using var hidden = new InMemoryStarHost { Extra = builder => builder.UseSetting("ApiDocumentation:Published", "false") };
        Assert.Equal(HttpStatusCode.NotFound, (await hidden.CreateClient().GetAsync(path)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await hidden.CreateClient().GetAsync("/health/live")).StatusCode);
    }

    private static void InterlockedMax(ref int target, int value)
    {
        int seen;
        while ((seen = Volatile.Read(ref target)) < value && Interlocked.CompareExchange(ref target, value, seen) != seen) { }
    }
}
