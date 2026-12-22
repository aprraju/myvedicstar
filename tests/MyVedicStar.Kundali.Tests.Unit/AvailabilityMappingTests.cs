using System.Text.Json;
using Xunit;

namespace MyVedicStar.Kundali.Tests.Unit;

/// <summary>
/// api#311: the API emits exactly two availability states, and a non-computed one always carries a reason.
/// </summary>
/// <remarks>
/// <para>
/// Coordinator decision on the issue: <c>computed</c> and <c>unsupported</c> are the only states this API will ever
/// emit. <c>stale</c>, <c>not-found</c> and <c>error</c> are unreachable by design - staleness is a property of a
/// client-held copy, a missing profile is a 401/404 from the transport, and a compute failure is a 5xx rather than a
/// 200 carrying a flag.
/// </para>
/// <para>
/// The <c>UnvalidatedReference</c> mapping: <c>birth-time-unknown</c> is explicitly prohibited because an unvalidated
/// ascendant is not an inexact birth time. ui#179 added <c>unvalidated-reference</c> to the UI's assessment reason
/// enum, with its own sentence, so the API passes it through (it had been mapped to <c>unknown</c>, which showed
/// Ashtakavarga as "the reason was not reported" in production).
/// </para>
/// </remarks>
public sealed class AvailabilityMappingTests
{
    [Fact]
    public void An_unvalidated_reference_passes_through_and_is_never_birth_time_unknown()
    {
        var mapped = MyVedicStar.API.Contracts.AvailabilityReason.From(
            MyVedicStar.Kundali.Shared.KundaliUnsupportedReasons.UnvalidatedReference);

        Assert.Equal("unvalidated-reference", mapped);

        // The sentence the facade comment warns about: an unvalidated ascendant is not an inexact birth time, and
        // telling the user to fix a birth time that is already correct is the worst version of this bug.
        Assert.NotEqual("birth-time-unknown", mapped);
    }

    [Theory]
    [InlineData("engine-unavailable")]
    [InlineData("birth-time-unknown")]
    [InlineData("birth-time-approximate")]
    public void A_reason_the_UI_enum_already_knows_is_passed_through_unchanged(string reason)
    {
        Assert.Equal(reason, MyVedicStar.API.Contracts.AvailabilityReason.From(reason));
    }

    [Fact]
    public void An_unrecognised_reason_does_not_leak_into_the_payload()
    {
        // The UI reason enum is closed. Sending a string it does not know makes safeParse fail, which is how the
        // section stopped rendering in production before api#308. An unknown backend value becomes "unknown".
        Assert.Equal("unknown", MyVedicStar.API.Contracts.AvailabilityReason.From("some-future-reason"));
        // An engine value the UI enum does not carry falls back too: requires-exact-birth-time is an engine
        // reason, not one of the 14 UI enum members (verified against kundali-yogas.ts assessmentReasonValues).
        Assert.Equal("unknown", MyVedicStar.API.Contracts.AvailabilityReason.From("requires-exact-birth-time"));
    }
}
