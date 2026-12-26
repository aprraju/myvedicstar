using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Xunit;

namespace MyVedicStar.Host.Tests.Integration;

/// <summary>Deleting a profile leaves nothing of it behind, whatever was running or cached.</summary>
public sealed class ProfileDeletionLeftoversTests
{
    private static async Task<Guid> Create(HttpClient client)
    {
        using var response = await client.PostAsJsonAsync("/api/v1/vedic-profiles", new
        {
            name = "Canary Person", dateOfBirth = "1990-05-06", birthTimeMode = "Known", birthTime = "10:20:30",
            birthTimeFrom = "10:20:30", birthTimeTo = "10:20:30", locationName = "Hyderabad", latitude = 17.38,
            longitude = 78.48, timezoneId = "Asia/Kolkata", gender = "Other", relationship = "Son",
        });
        return (await response.EnsureSuccessStatusCode().Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();
    }

    [Theory]
    [InlineData("generation")]
    [InlineData("yearly chart")]
    public async Task A_write_that_overlaps_the_deletion_is_undone(string write)
    {
        using var host = new InMemoryStarHost();
        using var client = host.ClientFor("a");
        var id = await Create(client);
        var reached = new TaskCompletionSource();
        var release = new TaskCompletionSource();
        host.BeforeSnapshotSave = host.BeforeYearSave = async () => { reached.SetResult(); await release.Task; };

        var running = write == "generation"
            ? client.PostAsync($"/api/v1/kundali/{id}/generations", null)
            : client.GetAsync($"/api/v1/kundali/{id}/sections/varshaphal?year=2020");
        await reached.Task.WaitAsync(TimeSpan.FromSeconds(30));
        Assert.Equal(HttpStatusCode.NoContent, (await client.DeleteAsync($"/api/v1/vedic-profiles/{id}")).StatusCode);
        release.SetResult();

        Assert.Equal(HttpStatusCode.NotFound, (await running).StatusCode);
        Assert.Empty(host.Snapshots);
        Assert.Empty(host.Years);
    }

    [Fact]
    public async Task The_cached_overview_never_holds_the_birth_details_and_the_answer_always_does()
    {
        using var host = new InMemoryStarHost();
        using var client = host.ClientFor("a");
        var id = await Create(client);

        var calculated = await client.GetStringAsync($"/api/v1/kundali/{id}/overview");
        Assert.NotEmpty(host.Cached);
        var fromCache = await client.GetStringAsync($"/api/v1/kundali/{id}/overview");

        Assert.Equal(calculated, fromCache);
        Assert.Contains("Canary Person", fromCache, StringComparison.Ordinal);
        var cached = string.Join('\n', host.Cached.Values.Select(v => JsonSerializer.Serialize(v, v.GetType())));
        foreach (var personal in new[] { "Canary", "1990-05-06", "10:20:30", "Hyderabad", "17.38", "78.48" })
            Assert.DoesNotContain(personal, cached, StringComparison.Ordinal);
    }
}
