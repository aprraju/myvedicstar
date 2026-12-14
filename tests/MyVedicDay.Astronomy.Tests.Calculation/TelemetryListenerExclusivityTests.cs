using System.Collections.Concurrent;
using System.Diagnostics;
using System.Reflection;
using MyVedicStar.Astronomy.Core;

namespace MyVedicDay.Astronomy.Tests.Calculation;

/// <summary>
/// api#287. Records whether a foreign span is observable on the astronomy source during a listener-installing test.
/// </summary>
/// <remarks>
/// <para>
/// <b>This is a diagnostic, not a guard.</b> It was written to detect concurrent emission from a sibling listener class.
/// Measured against a deliberately un-serialised collection it <b>did not fail</b> (3 full runs), because xUnit starts
/// classes far enough apart that the windows rarely overlap — the same reason the original flake only fired about one
/// run in three. A check that cannot reliably detect its own target must not be shipped as proof of absence; that is the
/// exact error this whole thread was about.
/// </para>
/// <para>
/// So it is kept for what it <i>can</i> do: assert the listener is attached and the source is live, which makes the
/// absence assertions meaningful when they run. Exclusivity itself rests on
/// <see cref="ProcessWideStateCollection"/> being the single serialised collection for every process-wide-state test,
/// not on this test observing a race.
/// </para>
/// </remarks>
[Collection(ProcessWideStateCollection.Name)]
public sealed class TelemetryListenerExclusivityTests
{
    [Fact]
    public void The_astronomy_source_is_live_so_the_absence_assertions_are_not_vacuous()
    {
        var marker = $"api287-liveness-{Guid.NewGuid():N}";
        var observed = new ConcurrentBag<string>();

        using var listener = new ActivityListener
        {
            ShouldListenTo = source => source.Name == AstronomyObservability.ActivitySourceName,
            Sample = (ref ActivityCreationOptions<ActivityContext> _) => ActivitySamplingResult.AllDataAndRecorded,
            ActivityStopped = activity => observed.Add(activity.OperationName)
        };
        ActivitySource.AddActivityListener(listener);

        using (var activity = AstronomyObservability.ActivitySource.StartActivity(marker))
        {
            activity?.SetTag("astronomy.body", "Sun");
        }

        Assert.Contains(marker, observed);
    }

    [Fact]
    public void Exactly_one_serialised_collection_exists_in_this_assembly()
    {
        // The liveness test above cannot detect the race (it was measured: 3 full runs un-serialised, no failure). So
        // exclusivity is enforced structurally, here: a second [CollectionDefinition(..., DisableParallelization = true)]
        // creates a SECOND serial domain, and xUnit runs distinct collections concurrently with each other. That is how
        // the original two-collection defect survived - two collections looked like "serialised" but were not
        // serialised against each other. There must be one, so there must be a test that says so.
        var serialised = typeof(TelemetryListenerExclusivityTests).Assembly
            .GetTypes()
            .Select(type => type.GetCustomAttributes<CollectionDefinitionAttribute>(inherit: false)
                .FirstOrDefault() is { } attribute
                ? new { type.Name, attribute.DisableParallelization }
                : null)
            .Where(definition => definition is not null && definition.DisableParallelization)
            .Select(definition => definition!.Name)
            .ToArray();

        Assert.True(
            serialised.Length == 1,
            $"Exactly one DisableParallelization collection must exist; found {serialised.Length}: "
            + $"{string.Join(", ", serialised)}. Two such collections run concurrently with each other, so the "
            + "process-wide-state tests would not be mutually exclusive (api#287).");
    }
}
