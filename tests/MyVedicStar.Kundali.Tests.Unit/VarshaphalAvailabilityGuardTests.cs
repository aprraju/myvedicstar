using System.Text.Json;
using MyVedicStar.API.Contracts;
using MyVedicStar.Kundali.Business;
using MyVedicStar.Kundali.Shared;

namespace MyVedicStar.Kundali.Tests.Unit;

/// <summary>
/// api#322 follow-up (api-developer8 slice): the alerts and varshaphal fixes landed with a single "happy path"
/// fixture each (#335 exists because the alerts grouping test had one consent row). This file checks the varshaphal
/// guard the same way: which availability states does the API actually produce, and does the UI schema accept
/// every one of them?
/// </summary>
/// <remarks>
/// <para>
/// The UI contract is a discriminated union on <c>availability</c>: <c>computed</c> carries a chart, every other
/// value carries a reason and no chart. The API record <see cref="KundaliVarshaphalResponse"/> has an
/// <c>Availability</c> and a <c>Reason</c> and NO chart field - so the only shape it can ever emit is the gap
/// branch, and a payload that claimed <c>computed</c> could not carry the chart the schema requires. That is a
/// property of the record, not a test fixture, and it is asserted below rather than assumed.
/// </para>
/// <para>
/// The four <see cref="KundaliVarshaphalReasons"/> members are all mapped onto the UI's closed reason enum by
/// <see cref="KundaliVarshaphalResponse.From(MyVedicStar.Kundali.Shared.KundaliVarshaphalSection)"/>; a mapping
/// that let an unknown string through would fail the client's safeParse and stop the section rendering at all.
/// The guard therefore iterates every member of <see cref="KundaliVarshaphalReasons.All"/> instead of only the
/// one the facade currently returns.
/// </para>
/// </remarks>
public sealed class VarshaphalAvailabilityGuardTests
{
    private static readonly JsonSerializerOptions ApiJson = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
    };

    [Fact]
    public void Every_varshaphal_reason_the_section_can_carry_serialises_to_what_the_UI_schema_accepts()
    {
        // The facade can only produce NotAvailable today, so a guard that calls only GetVarshaphalAsync proves one
        // row. Iterate the WHOLE closed set: each reason must survive the mapping and parse against the real schema.
        foreach (var reason in KundaliVarshaphalReasons.All)
        {
            var section = new KundaliVarshaphalSection(false, reason);
            var json = JsonSerializer.Serialize(KundaliVarshaphalResponse.From(section), ApiJson);
            UiContractConformanceTests.AssertUiSchemaAccepts(
                "kundali-varshaphal.ts", "varshaphalResponseSchema", json, $"varshaphal:{reason}");
        }
    }

    [Fact]
    public void The_computed_availability_cannot_be_produced_by_this_response_record()
    {
        // The union's computed branch carries a required chart; the record has no chart field at all. A guard that
        // "covered" computed would have to hand-build a response the API cannot produce - the #309 trap. Assert the
        // absence instead: the record exposes exactly Availability and Reason.
        var properties = typeof(KundaliVarshaphalResponse).GetProperties()
            .Select(property => property.Name)
            .OrderBy(name => name, StringComparer.Ordinal)
            .ToArray();
        Assert.Equal(["Availability", "Reason"], properties);
    }

    [Fact]
    public void The_discriminated_union_rejects_a_gap_that_also_carries_a_chart()
    {
        // The strict schema's point: "could not compute" and "here is the result" cannot both be true. This pins the
        // rejection so a future API change that started sending a chart beside unsupported would fail here, not in
        // production.
        var json = "{\"availability\":\"unsupported\",\"reason\":\"engine-unavailable\",\"chart\":{}}";
        Assert.Throws<Xunit.Sdk.TrueException>(() =>
            UiContractConformanceTests.AssertUiSchemaAccepts(
                "kundali-varshaphal.ts", "varshaphalResponseSchema", json, "varshaphal:chart-beside-gap"));
    }
}
