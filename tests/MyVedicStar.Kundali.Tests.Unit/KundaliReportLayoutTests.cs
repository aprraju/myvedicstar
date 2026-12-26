using System.Text;
using MyVedicStar.Kundali.Business;
using MyVedicStar.Kundali.Shared;
using Xunit;

namespace MyVedicStar.Kundali.Tests.Unit;

/// <summary>
/// The laid-out report: chapters with a contents page, tables, and charts in each chart style. Synthetic values only; the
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

    private static readonly KundaliReportChart SampleChart = new("Lagna chart (D1)",
        new Dictionary<string, IReadOnlyList<KundaliReportChartLabel>>
        {
            ["Leo"] = [new("Su", "12R")], ["Cancer"] = [new("Mo")],
        }, "Aries") { Caption = "Lagna (ascendant) in Aries; houses are counted from it." };

    private static string Drawn(string style, KundaliReportChart chart)
    {
        var plan = Plan((KundaliSections.Charts,
            [new KundaliReportChapter("Birth charts", [new KundaliReportCharts([chart])])]));
        return Text(plan with { Context = plan.Context! with { ChartStyle = style } });
    }

    /// <summary>Where a text was drawn on the page, in points.</summary>
    private static (float X, float Y) At(string text, string label)
    {
        var match = System.Text.RegularExpressions.Regex.Match(text,
            @"1 0 0 1 ([\d.]+) ([\d.]+) Tm \(" + System.Text.RegularExpressions.Regex.Escape(label) + @"\) Tj");
        Assert.True(match.Success, $"'{label}' was not drawn.");
        return (float.Parse(match.Groups[1].Value, System.Globalization.CultureInfo.InvariantCulture),
            float.Parse(match.Groups[2].Value, System.Globalization.CultureInfo.InvariantCulture));
    }

    [Theory]
    [InlineData("south-indian")]
    [InlineData("north-indian")]
    [InlineData("east-indian")]
    public void A_chart_names_every_sign_and_places_each_planet_under_its_own(string style)
    {
        var text = Drawn(style, SampleChart);

        Assert.Contains("(Lagna chart \\(D1\\))", text, StringComparison.Ordinal);
        Assert.Contains("(Lagna \\(ascendant\\) in Aries; houses are counted from it.)", text, StringComparison.Ordinal);
        foreach (var sign in KundaliSigns.All) Assert.Contains($"({sign})", text, StringComparison.Ordinal);
        foreach (var (planet, sign) in new[] { ("Su", "Leo"), ("Mo", "Cancer") })
        {
            var (planetAt, signAt) = (At(text, planet), At(text, sign));
            Assert.InRange(signAt.Y - planetAt.Y, 4f, 14f);
            Assert.InRange(Math.Abs(signAt.X - planetAt.X), 0f, 20f);
        }

        Assert.InRange(At(text, "Asc").Y - At(text, "Aries").Y, 4f, 14f);
        Assert.Contains("(12R)", text, StringComparison.Ordinal);
    }

    [Fact]
    public void Each_style_puts_the_signs_where_the_pages_do()
    {
        // North: the first house is the top centre and the next is to its left. South: Aries is second in the top row.
        // East: Aries is the top centre and Capricorn the right.
        var north = Drawn("north-indian", SampleChart with { AscendantSign = "Libra" });
        Assert.True(At(north, "Libra").Y > At(north, "Aries").Y);
        Assert.True(At(north, "Scorpio").X < At(north, "Libra").X);

        var south = Drawn("south-indian", SampleChart);
        Assert.True(At(south, "Pisces").X < At(south, "Aries").X);
        Assert.Equal(At(south, "Pisces").Y, At(south, "Taurus").Y, 0.5f);

        var east = Drawn("east-indian", SampleChart);
        Assert.True(At(east, "Taurus").X < At(east, "Aries").X);
        Assert.True(At(east, "Capricorn").X > At(east, "Aries").X);
    }

    [Theory]
    [InlineData("south-indian")]
    [InlineData("north-indian")]
    [InlineData("east-indian")]
    public void A_crowded_sign_still_prints_every_planet(string style)
    {
        string[] planets = ["Su", "Mo", "Ma", "Me", "Ju", "Ve", "Sa", "Ra", "Ke"];
        foreach (var sign in KundaliSigns.All)
        {
            var text = Drawn(style, SampleChart with
            {
                Labels = new Dictionary<string, IReadOnlyList<KundaliReportChartLabel>>
                {
                    [sign] = planets.Select(planet => new KundaliReportChartLabel(planet, "29R")).ToArray(),
                },
            });
            Assert.All(planets, planet => Assert.Contains($"({planet})", text, StringComparison.Ordinal));
        }
    }

    [Fact]
    public void A_section_whose_reads_all_failed_still_appears_and_says_so()
    {
        var text = Text(Plan((KundaliSections.Bala, [])));

        Assert.Contains("(Shadbala and Bhava Bala)", text, StringComparison.Ordinal);
        Assert.Contains("No content was available for this section", text, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(0.0, "0\u00B000\u2032")]
    [InlineData(135.5, "15\u00B030\u2032")]
    [InlineData(359.999, "29\u00B059\u2032")]
    public void A_degree_in_its_sign_is_cut_to_the_minute_as_on_the_pages(double longitude, string expected) =>
        Assert.Equal(expected, KundaliReportComposer.DegreeInSign(longitude));

    [Theory]
    [InlineData("bphs-7", "Bphs 7")]
    [InlineData("OwnSign", "Own sign")]
    [InlineData("great-friend", "Great friend")]
    public void Codes_are_printed_as_words(string code, string expected) =>
        Assert.Equal(expected, KundaliReportComposer.Humanize(code));

    /// <summary>Counted from a first house, Aries' total would read as the first house's; the page fixes the signs.</summary>
    [Fact]
    public void The_sarva_chart_is_drawn_by_fixed_signs_in_every_chart_style()
    {
        var chapter = KundaliReportComposer.Ashtakavarga(new KundaliAshtakavargaSection("v",
            new Dictionary<string, IReadOnlyList<int>>(), Enumerable.Range(21, 12).ToArray(),
            new KundaliAshtakavargaTotals(new Dictionary<string, int>(), 318), []));
        var chart = Assert.Single(Assert.Single(chapter!.Blocks.OfType<KundaliReportCharts>()).Charts);

        Assert.Equal(Drawn("south-indian", chart), Drawn("north-indian", chart));
        Assert.Equal(Drawn("south-indian", chart), Drawn("east-indian", chart));
        Assert.NotEqual(Drawn("south-indian", SampleChart), Drawn("north-indian", SampleChart));
    }

    [Fact]
    public void Divisional_charts_get_a_sign_table_and_a_drawn_chart_each()
    {
        KundaliChartsSection Varga(int division, string sunSign) => new(division, division == 1 ? "Rasi" : "Navamsa",
            [new KundaliChartHouse(sunSign, [new KundaliChartPlacement("Sun", sunSign, 3m)])],
            new KundaliChartPrecision("validated", null), "Aries");

        var chapter = KundaliReportComposer.Divisional(new KundaliVargasSection([Varga(1, "Leo"), Varga(9, "Libra")]));

        Assert.NotNull(chapter);
        var table = Assert.Single(chapter.Blocks.OfType<KundaliReportTable>());
        Assert.Equal(["Planet", "D1", "D9"], table.Header);
        Assert.Contains(table.Rows, row => row.SequenceEqual(["Sun", "Leo", "Lib"]));
        Assert.Contains(table.Rows, row => row.SequenceEqual(["Lagna", "Ari", "Ari"]));
        Assert.Equal(["D1 Rasi", "D9 Navamsa"],
            Assert.Single(chapter.Blocks.OfType<KundaliReportCharts>()).Charts.Select(chart => chart.Title));
    }
}
