namespace MyVedicDay.Astronomy.Tests.Calculation;

/// <summary>
/// The single collection for tests that touch <b>process-wide</b> state: telemetry listeners and the TT conversion seam.
/// </summary>
/// <remarks>
/// <para>
/// <c>MeterListener</c> and <c>ActivityListener</c> are process-global, not per-test, and xUnit runs test <i>classes</i>
/// in parallel by default. Two classes that each attach a listener can therefore observe each other's measurements and
/// spans concurrently, so a test asserting "this identifier appears nowhere" fails on a span emitted by a sibling class
/// in that instant (api#287).
/// </para>
/// <para>
/// <b>Why one collection and not two.</b> <c>DisableParallelization</c> serialises tests <i>within</i> a collection; it
/// does not serialise two collections against each other. Two non-parallel collections are two independent serial
/// domains that can still run concurrently — the same defect through a different door. Every class that installs a
/// listener or mutates the shared TT seam belongs here, so they are all mutually exclusive.
/// </para>
/// <para>
/// This applies to this collection only; the rest of the assembly stays parallel.
/// </para>
/// </remarks>
[CollectionDefinition(Name, DisableParallelization = true)]
public sealed class ProcessWideStateCollection
{
    public const string Name = "Process-wide state (telemetry listeners, TT seam)";
}
