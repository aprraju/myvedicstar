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
    public void A_computed_section_serialises_to_the_computed_branch_with_no_reason_and_parses()
    {
        // api#210: the computed branch exists now. It must carry the chart and no reason (the strict union rejects a
        // computed payload with a reason key). The annual ascendant is now computed, not withheld: the engine returns
        // Charak's Varshapravesha lagna and the UI's varshaphalChartSchema REQUIRES a non-empty annualAscendant
        // ("a chart with no ascendant is not a chart"), so a withheld ascendant could never parse.
        var chart = new KundaliAnnualChart(2026, 41, 3, new DateTimeOffset(2026, 8, 13, 22, 41, 7, TimeSpan.Zero),
            117.6867, "Lahiri", 24.21, [new KundaliAnnualGraha("Sun", 117.6867, "Cancer")],
            [new KundaliUnsupportedField("varshaphal/annual/mars", "not-implemented")],
            AnnualAscendantSiderealLongitude: 117.6867);
        var json = JsonSerializer.Serialize(KundaliVarshaphalResponse.From(KundaliVarshaphalSection.Computed(chart)),
            ApiJson);

        using var document = JsonDocument.Parse(json);
        Assert.False(document.RootElement.TryGetProperty("reason", out _));
        Assert.True(document.RootElement.GetProperty("chart").TryGetProperty("annualAscendant", out _));
        UiContractConformanceTests.AssertUiSchemaAccepts(
            "kundali-varshaphal.ts", "varshaphalResponseSchema", json, "varshaphal:computed");
    }

    [Fact]
    public void A_graha_longitude_is_written_as_sign_and_arc_to_the_arcsecond()
    {
        var chart = new KundaliAnnualChart(2026, 41, 3, DateTimeOffset.UnixEpoch, 117.6867, "Lahiri", 24.21,
            [new KundaliAnnualGraha("Sun", 117.6867, "Cancer")], []);

        var values = KundaliVarshaphalChartResponse.From(chart).Values;

        Assert.Contains(values, value => value.Path == "varshaphal/annual/sun" && value.Value == "Cancer 27°41′12″");
        Assert.Contains(values, value => value.Path == "varshaphal/natal/sun" && value.Value == "Cancer 27°41′12″");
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
