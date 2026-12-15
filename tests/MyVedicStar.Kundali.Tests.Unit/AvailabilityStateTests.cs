using System.Text.Json;
using MyVedicStar.API.Contracts;
using Xunit;

namespace MyVedicStar.Kundali.Tests.Unit;

/// <summary>
/// api#311: a section the engine could not build must not serialise as <c>availability:"computed"</c>.
/// </summary>
/// <remarks>
/// <para>
/// The facade returns an Ashtakavarga section with empty Bhinna/Sarva and two UnvalidatedReference entries when the
/// ascendant is unvalidated. The response record then hardcoded "computed", so that section reached the UI as a
/// computed chart with no bindus - the "empty array alone" shape the schema comment calls a day-one bug, and
/// indistinguishable from a real chart that happens to have nothing to show.
/// </para>
/// <para>
/// The reason code is deliberately NOT asserted here: which enum value an unvalidated reference maps to is an open
/// decision on the issue. What is asserted is that the availability is no longer a flat lie.
/// </para>
/// </remarks>
public sealed class AvailabilityStateTests
{
    private static readonly JsonSerializerOptions ApiJson = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
    };

    [Fact]
    public void An_unbuildable_ashtakavarga_section_is_not_serialised_as_computed()
    {
        // Exactly what KundaliFacade.GetAshtakavargaAsync returns when sign references are incomplete.
        var section = new MyVedicStar.Kundali.Shared.KundaliAshtakavargaSection(
            "ashtakavarga-0",
            new Dictionary<string, IReadOnlyList<int>>(),
            [],
            new MyVedicStar.Kundali.Shared.KundaliAshtakavargaTotals(
                new Dictionary<string, int>(), 0),
            [
                new MyVedicStar.Kundali.Shared.KundaliUnsupportedField(
                    "Bhinna", MyVedicStar.Kundali.Shared.KundaliUnsupportedReasons.UnvalidatedReference),
                new MyVedicStar.Kundali.Shared.KundaliUnsupportedField(
                    "Sarva", MyVedicStar.Kundali.Shared.KundaliUnsupportedReasons.UnvalidatedReference),
            ]);

        var response = KundaliAshtakavargaResponse.From(section);
        using var doc = JsonDocument.Parse(JsonSerializer.Serialize(response, ApiJson));

        var availability = doc.RootElement.GetProperty("availability").GetString();

        // The defect: today this is "computed" with bhinna:[] and sarva:[].
        Assert.NotEqual("computed", availability);

        // Saying "unsupported" without a reason is the same defect one field over: the schema requires a reason
        // for a non-computed availability, and a user cannot act on a bare state.
        Assert.True(doc.RootElement.TryGetProperty("reason", out var reason),
            "a non-computed availability must carry a reason");
        Assert.False(string.IsNullOrWhiteSpace(reason.GetString()),
            "the reason must say something, not be an empty string");
    }

    [Fact]
    public void A_genuinely_computed_ashtakavarga_section_still_serialises_as_computed()
    {
        // The guard against over-correcting: a section with data and no unsupported entries is computed, and must
        // stay that way. Without this, "never emit computed" would satisfy the test above.
        var section = new MyVedicStar.Kundali.Shared.KundaliAshtakavargaSection(
            "ashtakavarga-0",
            new Dictionary<string, IReadOnlyList<int>> { ["Sun"] = [1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12] },
            [3, 6, 9, 12, 15, 18, 21, 24, 27, 30, 33, 36],
            new MyVedicStar.Kundali.Shared.KundaliAshtakavargaTotals(
                new Dictionary<string, int> { ["Sun"] = 78 }, 78),
            []);

        var response = KundaliAshtakavargaResponse.From(section);
        using var doc = JsonDocument.Parse(JsonSerializer.Serialize(response, ApiJson));

        Assert.Equal("computed", doc.RootElement.GetProperty("availability").GetString());
        Assert.False(doc.RootElement.TryGetProperty("reason", out _),
            "a computed section must not carry a reason");
    }
}
