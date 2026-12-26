using MyVedicStar.Kundali.Business;
using MyVedicStar.Kundali.Shared;
using Xunit;

namespace MyVedicStar.Kundali.Tests.Unit;

/// <summary>
/// The report says what the Kundali pages say. Expected sentences are copied from the web catalogue (<c>kundali.*</c> in
/// <c>en.ts</c>); a value that is missing is explained with the page's sentence, never with a field name or a code.
/// </summary>
public sealed class KundaliReportWordingTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 22, 10, 0, 0, TimeSpan.Zero);

    private static string Words(KundaliReportChapter? chapter) => string.Join("\n", (chapter?.Blocks ?? []).SelectMany(
        block => block switch
        {
            KundaliReportSubheading heading => [heading.Text],
            KundaliReportParagraph paragraph => [paragraph.Text],
            KundaliReportFacts facts => facts.Facts.Select(fact => $"{fact.Label}: {fact.Value}"),
            KundaliReportTable table => table.Rows.Prepend(table.Header).Select(row => string.Join(" | ", row)),
            KundaliReportCharts charts => charts.Charts.Select(chart => $"[{chart.Title}] {chart.Caption}"),
            _ => Array.Empty<string>(),
        }));

    private static KundaliUnsupportedField Gap(string path, string reason) => new(path, reason);

    [Fact]
    public void The_overview_never_mentions_the_key_placements_it_does_not_have()
    {
        var overview = new KundaliOverview(Guid.NewGuid(), new KundaliBirthDetails("Sample", new DateOnly(1990, 1, 15),
                KundaliBirthTimeMode.Unknown, null, null, null, "Pune", 18.5m, 73.8m, "Asia/Kolkata"),
            new KundaliOverviewConventions("analytical", "analytical", "Lahiri", "WholeSign", "Mean", "Sidereal"),
            null, "Leo", "Capricorn", null, [],
            [Gap("KeyPlacements", "engine-unavailable"), Gap("Ascendant", "birth-time-unknown")]);

        var chapters = KundaliReportComposer.Overview(overview, null, null).ToArray();
        var words = string.Join("\n", chapters.Select(Words));

        Assert.Equal(["Birth details", "Astrological overview"], chapters.Select(chapter => chapter.Title));
        Assert.Contains("Time of birth: Not recorded", words, StringComparison.Ordinal);
        Assert.Contains("Ascendant (Lagna): Not available", words, StringComparison.Ordinal);
        Assert.Contains("Calculated with the analytical ephemeris, Lahiri ayanamsa, whole-sign houses.", words,
            StringComparison.Ordinal);
        Assert.DoesNotContain("placements", words, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("unavailable", words, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void Predictions_and_remedies_are_announced_as_coming_soon()
    {
        var chapter = KundaliReportComposer.ComingSoon();

        Assert.Equal("AI predictions and remedies", chapter.Title);
        Assert.Equal("AI predictions and remedies are coming soon.", Words(chapter));
    }

    [Theory]
    [InlineData("birth-time-unknown", "no birth time is recorded on this profile")]
    [InlineData("birth-time-approximate", "the birth time is only approximate")]
    [InlineData("engine-unavailable", "temporarily unavailable")]
    public void A_section_that_could_not_be_calculated_says_why_in_words(string code, string reason)
    {
        var expected = $"This section could not be calculated: {reason}.";
        KundaliUnsupportedField[] gaps = [Gap("Any", code)];

        Assert.Equal(expected, Words(KundaliReportComposer.Bhavas(new KundaliBhavasSection("Sripati", "v", [], null,
            gaps))));
        Assert.Equal(expected, Words(KundaliReportComposer.Kp(new KundaliKpSection("KP", null, "Placidus", "Mean", [],
            [], [], [], gaps))));
        Assert.Equal(expected, Words(KundaliReportComposer.Bala(new KundaliBalaSection("v", "rupas", false, [], [],
            gaps))));
        Assert.Equal(expected, Words(KundaliReportComposer.Yogas(new KundaliYogasSection("v", [], [], gaps))));
    }

    [Theory]
    [InlineData("unvalidated-reference", "birth-time-unknown", "A birth time is needed to calculate this chart.")]
    [InlineData("validated", "engine-unavailable", "This chart is not available yet.")]
    public void A_chart_without_positions_is_explained_and_not_drawn(string status, string reason, string sentence)
    {
        var chapter = KundaliReportComposer.MainCharts([new KundaliChartsSection(1, "Rasi",
            [new KundaliChartHouse("Aries", [])], new KundaliChartPrecision(status, reason))], null);

        Assert.Empty(chapter!.Blocks.OfType<KundaliReportCharts>());
        Assert.Contains(sentence, Words(chapter), StringComparison.Ordinal);
    }

    [Fact]
    public void The_moon_chart_is_the_birth_chart_counted_from_the_moon()
    {
        var chapter = KundaliReportComposer.MainCharts([new KundaliChartsSection(1, "Rasi",
        [
            new KundaliChartHouse("Leo", [new KundaliChartPlacement("Moon", "Leo", 4.9m)]),
            new KundaliChartHouse("Aries", [new KundaliChartPlacement("Sun", "Aries", 12.2m)]),
        ], new KundaliChartPrecision("validated", null), "Aries")], null);

        var charts = Assert.Single(chapter!.Blocks.OfType<KundaliReportCharts>()).Charts;
        Assert.Equal(["Lagna chart (D1)", "Moon chart"], charts.Select(chart => chart.Title));
        Assert.Equal(("Leo", "Moon", "Moon in Leo; houses are counted from it."),
            (charts[1].AscendantSign, charts[1].Marker, charts[1].Caption));
        Assert.Equal("4", Assert.Single(charts[0].Labels["Leo"]).Note);
        Assert.Equal("", Assert.Single(charts[1].Labels["Leo"]).Note);
    }

    [Fact]
    public void A_yoga_shows_its_verdict_and_only_the_text_the_page_shows()
    {
        static KundaliYogaAssessment Yoga(string name, string status, string scope = "natal") => new(name, name, scope,
            status, [], ["internal supporting note"], [], [], [], true, "some-code", [], "What it means.",
            "Why it cannot be decided.");

        var words = Words(KundaliReportComposer.Yogas(new KundaliYogasSection("v",
            [Yoga("Gaja Kesari", "satisfied"), Yoga("Raja", "not-satisfied"), Yoga("Sade", "satisfied", "transit")],
            [Yoga("Kala Sarpa", "indeterminate")], [])));

        Assert.Contains("Gaja Kesari | Present | What it means.", words, StringComparison.Ordinal);
        Assert.Contains("Raja | Not present | \n", words, StringComparison.Ordinal);
        Assert.Contains("Kala Sarpa | Cannot be determined | Why it cannot be decided.", words, StringComparison.Ordinal);
        Assert.Contains("Transit findings\n", words, StringComparison.Ordinal);
        Assert.DoesNotContain("internal", words, StringComparison.Ordinal);
        Assert.DoesNotContain("some-code", words, StringComparison.Ordinal);
        Assert.Equal("No yogas or doshas were found for this profile.",
            Words(KundaliReportComposer.Yogas(new KundaliYogasSection("v", [], [], []))));
    }

    [Fact]
    public void Sade_sati_reads_as_on_the_transits_page()
    {
        static KundaliSadeSati Period(bool active, int startsInDays) => new("rising", active, "Leo",
            Now.AddDays(startsInDays), Now.AddDays(startsInDays + 900), false, []);
        static string Read(KundaliSadeSati? sadeSati, params KundaliUnsupportedField[] gaps) => Words(
            KundaliReportComposer.Transits(new KundaliTransitsSection(Now, "UTC", Now, Now, null, null, sadeSati, [],
                gaps)));

        Assert.Contains("No Sade Sati period applies to this profile.",
            Read(null, Gap("SadeSati", "no-interval-in-span")), StringComparison.Ordinal);
        Assert.Contains("Sade Sati could not be calculated (temporarily unavailable).",
            Read(null, Gap("SadeSati", "engine-unavailable")), StringComparison.Ordinal);
        Assert.Contains("Sade Sati begins Jan 1, 2027.",
            Read(Period(false, 10), Gap("SadeSati.Active", "not-yet-active")), StringComparison.Ordinal);
        Assert.Contains("This profile is not in a Sade Sati phase at the reference instant.", Read(Period(false, -10)),
            StringComparison.Ordinal);
        Assert.Contains("Phase: Rising (first phase)", Read(Period(true, -10)), StringComparison.Ordinal);
    }

    [Fact]
    public void The_annual_chart_is_part_of_the_report()
    {
        var chart = new KundaliAnnualChart(2026, 36, 1, Now, 270.5, "Lahiri", 24.2, [new("Sun", 270.5, "Capricorn")],
            [Gap("varshaphal/annual/muntha", "birth-time-unknown")]);

        var words = Words(KundaliReportComposer.Varshaphal(new KundaliVarshaphalSection(true, "", chart)));

        Assert.Contains("Varsha year 2026: the chart cast for the Sun's return to its birth position.", words,
            StringComparison.Ordinal);
        Assert.Contains("Sun at the return | Capricorn 0\u00B030\u203200\u2033", words, StringComparison.Ordinal);
        Assert.Contains("Muntha was not provided (no birth time was recorded).", words, StringComparison.Ordinal);
        Assert.StartsWith("The annual chart is not available yet. ",
            Words(KundaliReportComposer.Varshaphal(KundaliVarshaphalSection.NotAvailable)), StringComparison.Ordinal);
    }

    [Fact]
    public void Withheld_birth_values_and_chara_karakas_keep_their_heading_and_say_why()
    {
        var birth = new KundaliBirthData(new DateOnly(1990, 1, 15), null, "Unknown", "Monday", "Pune", 18.5m, 73.8m,
            "Asia/Kolkata", null, null, null, new DateTime(1990, 1, 14, 23, 50, 0));
        var words = string.Join("\n", KundaliReportComposer.Overview(null, new KundaliBasicDetailsSection("v", birth, null,
            null, [Gap("Panchang", "birth-time-unknown"), Gap("Astronomy", "requires-exact-birth-time")]), null)
            .Select(Words));

        Assert.Contains("Birth Panchang\nNot available: no birth time was recorded.", words, StringComparison.Ordinal);
        Assert.Contains("Astronomical data\nNot available: an exact birth time is required.", words,
            StringComparison.Ordinal);
        // Local mean time can fall on the day before, so it carries its date.
        Assert.Contains("LMT at birth: Jan 14, 1990, 23:50:00", words, StringComparison.Ordinal);
        Assert.Contains("Chara karakas\nNot available: no birth time was recorded.", Words(KundaliReportComposer.Karakas(
            new KundaliKarakasSection("v", "bphs-7", [], [], [new KundaliSthiraKaraka("Sun", "father", null)],
                [Gap("Chara", "birth-time-unknown")]))), StringComparison.Ordinal);
    }

    [Fact]
    public void Divisional_charts_withheld_for_one_reason_say_it_once()
    {
        static KundaliChartsSection Varga(int division) => new(division, "Varga", [new KundaliChartHouse("Aries", [])],
            new KundaliChartPrecision("unvalidated-reference", "birth-time-unknown"));

        var words = Words(KundaliReportComposer.Divisional(new KundaliVargasSection([Varga(1), Varga(9), Varga(10)])));

        Assert.Equal(1, words.Split("cannot be drawn yet").Length - 1);
        Assert.Contains("A birth time is needed to calculate this chart.", words, StringComparison.Ordinal);
    }

    [Fact]
    public void The_kp_and_upagraha_tables_have_the_columns_of_the_page()
    {
        var kp = Words(KundaliReportComposer.Kp(new KundaliKpSection("KP", 23.9, "Placidus", "Mean", [],
            [new KundaliKpCusp(1, 10, "Aries", "Ashwini", 4, new KundaliKpLords("Mars", "Ketu", "Moon", "Sun"))], [],
            [new KundaliKpPlanetSignificators("Venus", "Rahu", [3], [5], [], [2, 7])], [])));
        var upagrahas = Words(KundaliReportComposer.Upagrahas(new KundaliUpagrahasSection("v",
            [new KundaliUpagraha("dhuma", "sun", 45.5, "Taurus", 15.5m, "Rohini", 2)], null, null, [])));

        Assert.Contains("Planet | Star lord | Level 1 | Level 2 | Level 3 | Level 4\nVenus | Rahu | 3 | 5", kp,
            StringComparison.Ordinal);
        Assert.Contains("Upagraha positions\nUpagraha | From | Longitude | Sign", upagrahas, StringComparison.Ordinal);
        Assert.Contains("Dhuma | Sun | 45\u00B030\u203200\u2033 | Taurus | 15\u00B030\u203200\u2033", upagrahas,
            StringComparison.Ordinal);
    }
}
