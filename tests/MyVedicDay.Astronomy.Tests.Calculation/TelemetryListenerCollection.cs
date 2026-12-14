namespace MyVedicDay.Astronomy.Tests.Calculation;

/// <summary>
/// The single collection for tests that install <b>process-wide</b> telemetry listeners.
/// </summary>
/// <remarks>
/// <para>
/// <c>MeterListener</c> and <c>ActivityListener</c> are process-global, not per-test. xUnit runs test <i>classes</i> in
/// parallel by default, so two classes that each attach a listener can observe each other's measurements and spans
/// concurrently - and a test asserting "this identifier appears nowhere" then fails on a span emitted by a sibling class
/// in that instant (api#287).
/// </para>
/// <para>
/// Disabling parallelisation for this collection makes those tests mutually exclusive, which restores the isolation
/// the assertions already assumed. It applies to listener-installing tests only; the rest of the assembly stays
/// parallel.
/// </para>
/// </remarks>
[CollectionDefinition(Name, DisableParallelization = true)]
public sealed class TelemetryListenerCollection
{
    public const string Name = "Telemetry listeners (process-wide)";
}
