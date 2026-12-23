using System.Text;
using MyVedicStar.Kundali.Business;
using MyVedicStar.Kundali.Shared;
using Xunit;

namespace MyVedicStar.Kundali.Tests.Unit;

/// <summary>
/// The laid-out report: chapters with a contents page, tables, and South Indian charts. Synthetic values only; the
/// composed host test (KundaliReportContentCompositionTests) checks the same layout over a real chart.
/// </summary>
public sealed class KundaliReportLayoutTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 22, 10, 0, 0, TimeSpan.Zero);

    private static KundaliShortReportPlan Plan(params (string Section, KundaliReportChapter[] Chapters)[] sections) =>
        KundaliShortReportPlan.ForVariant(KundaliReportVariants.Detailed,
            new KundaliReportRequest(KundaliReportVariants.Detailed, sections.Select(s => s.Section).ToArray()),
            Guid.NewGuid(), Guid.NewGuid(), 2, Now,
            new KundaliReportRenderContext(Guid.NewGuid(), "Sample Chart", sections.ToDictionary(s => s.Section,
                s => new KundaliReportSectionContent(s.Section, []) { Chapters = s.Chapters })));

    private static string Text(KundaliShortReportPlan plan) =>
        Encoding.Latin1.GetString(KundaliReportPdfWriter.Write(plan));

    [Fact]
    public void Every_chapter_is_listed_in_the_contents_with_the_page_it_starts_on()
    {
        var rows = Enumerable.Range(1, 120).Select(i => (IReadOnlyList<string>)[$"Row {i}", "x"]).ToArray();
        var text = Text(Plan(
            (KundaliSections.Overview, [new KundaliReportChapter("Birth details",
                [new KundaliReportFacts([new KundaliReportFact("Place of birth", "Pune, India")])])]),
            (KundaliSections.Dashas, [new KundaliReportChapter("Vimshottari dasha",
                [new KundaliReportTable(["Period", "Lord"], rows)])]),
            (KundaliSections.Yogas, [new KundaliReportChapter("Yogas and doshas",
                [new KundaliReportParagraph("Gaja Kesari Yoga: not satisfied.")])])));

        Assert.Contains("(Contents)", text, StringComparison.Ordinal);
        // Title page, Birth details on page 2 with the dasha table, which runs on for 120 rows: Yogas starts later.
        Assert.Contains("(Birth details)", text, StringComparison.Ordinal);
        Assert.Matches(@"\(Birth details\) Tj ET\n(.*\n)?BT [^\n]*\(2\) Tj ET", text);
        var pages = text.Split("/Type /Page ").Length - 1;
        Assert.True(pages >= 4, $"Expected the long table to paginate; got {pages} pages.");
        Assert.Contains($"(Page {pages} of {pages})", text, StringComparison.Ordinal);
        Assert.Contains("(Row 120)", text, StringComparison.Ordinal);
        // The table header is repeated on the page a table continues on.
        Assert.True(text.Split("(Period)").Length - 1 >= 2);
    }

    [Fact]
    public void A_chart_places_each_label_in_its_sign_and_marks_the_lagna()
    {
        var text = Text(Plan((KundaliSections.Charts, [new KundaliReportChapter("Lagna and Navamsa charts",
        [
            new KundaliReportCharts([new KundaliReportChart("Rashi (D1)",
                new Dictionary<string, IReadOnlyList<string>> { ["Leo"] = ["Su 12\u00B0"], ["Cancer"] = ["Mo"] },
                "Aries")])
        ])])));

        Assert.Contains("(Rashi \\(D1\\))", text, StringComparison.Ordinal);
        Assert.Contains("(Su 12\\260)", text, StringComparison.Ordinal);
        Assert.Contains("(Asc)", text, StringComparison.Ordinal);
        foreach (var sign in new[] { "Ar", "Ta", "Ge", "Cn", "Le", "Vi", "Li", "Sc", "Sg", "Cp", "Aq", "Pi" })
            Assert.Contains($"({sign})", text, StringComparison.Ordinal);
    }

    [Fact]
    public void A_section_whose_reads_all_failed_still_appears_and_says_so()
    {
        var text = Text(Plan((KundaliSections.Bala, [])));

        Assert.Contains("(Shadbala and Bhava Bala)", text, StringComparison.Ordinal);
        Assert.Contains("No content was available for this section", text, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(0.0, "Ar 0\u00B000'")]
    [InlineData(135.5, "Le 15\u00B030'")]
    [InlineData(359.99, "Pi 29\u00B059'")]
    public void A_longitude_is_printed_as_sign_and_degree(double longitude, string expected) =>
        Assert.Equal(expected, KundaliReportComposer.Position(longitude));

    [Theory]
    [InlineData("bphs-7", "Bphs 7")]
    [InlineData("OwnSign", "Own sign")]
    [InlineData("great-friend", "Great friend")]
    public void Codes_are_printed_as_words(string code, string expected) =>
        Assert.Equal(expected, KundaliReportComposer.Humanize(code));

    [Fact]
    public void Divisional_charts_get_a_sign_table_and_a_drawn_chart_each()
    {
        KundaliChartsSection Varga(int division, string sunSign) => new(division, "classical",
            [new KundaliChartHouse(sunSign, [new KundaliChartPlacement("Sun", sunSign, 3m)])],
            new KundaliChartPrecision("validated", null), "Aries");

        var chapter = KundaliReportComposer.Divisional(new KundaliVargasSection([Varga(1, "Leo"), Varga(9, "Libra")]));

        Assert.NotNull(chapter);
        var table = Assert.Single(chapter.Blocks.OfType<KundaliReportTable>());
        Assert.Equal(["Graha", "D1", "D9"], table.Header);
        Assert.Contains(table.Rows, row => row.SequenceEqual(["Sun", "Le", "Li"]));
        Assert.Contains(table.Rows, row => row.SequenceEqual(["Lagna", "Ar", "Ar"]));
        Assert.Equal(["Rashi (D1)", "Navamsa (D9)"],
            Assert.Single(chapter.Blocks.OfType<KundaliReportCharts>()).Charts.Select(chart => chart.Title));
    }
}
