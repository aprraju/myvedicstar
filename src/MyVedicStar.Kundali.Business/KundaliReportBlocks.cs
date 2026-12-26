namespace MyVedicStar.Kundali.Business;

/// <summary>
/// One chapter of a Kundali report: a titled part of the document that appears in its contents page. A requested
/// report section produces one or more chapters (the charts section, for example, carries the Lagna and Navamsa
/// charts, the divisional charts, the Bhava Chalit, KP and Jaimini).
/// </summary>
public sealed record KundaliReportChapter(string Title, IReadOnlyList<KundaliReportBlock> Blocks)
{
    /// <summary>True when the chapter has something to print.</summary>
    public bool HasContent => Blocks.Count > 0;
}

/// <summary>A printable element of a chapter. Closed set: the PDF writer draws each kind.</summary>
public abstract record KundaliReportBlock;

/// <summary>A sub-heading inside a chapter.</summary>
public sealed record KundaliReportSubheading(string Text) : KundaliReportBlock;

/// <summary>A paragraph of running text.</summary>
public sealed record KundaliReportParagraph(string Text, bool Muted = false) : KundaliReportBlock;

/// <summary>Indented lines, as the generic section formatter produces them.</summary>
public sealed record KundaliReportLines(IReadOnlyList<KundaliReportLine> Lines) : KundaliReportBlock;

/// <summary>Label and value pairs, printed two pairs to a row.</summary>
public sealed record KundaliReportFacts(IReadOnlyList<KundaliReportFact> Facts) : KundaliReportBlock;

/// <summary>One labelled value.</summary>
public sealed record KundaliReportFact(string Label, string Value);

/// <summary>
/// A table with a header row. <paramref name="Widths"/> are relative column widths (any positive numbers); null
/// shares the width equally. Cells that do not fit are shortened rather than overflowing into the next column.
/// </summary>
public sealed record KundaliReportTable(
    IReadOnlyList<string> Header,
    IReadOnlyList<IReadOnlyList<string>> Rows,
    IReadOnlyList<float>? Widths = null) : KundaliReportBlock;

/// <summary>Charts drawn in the account's chart style, two to a row.</summary>
public sealed record KundaliReportCharts(IReadOnlyList<KundaliReportChart> Charts) : KundaliReportBlock;

/// <summary>A planet in a chart, with its small raised note: the degree, R for retrograde, C for combust.</summary>
public sealed record KundaliReportChartLabel(string Text, string Note = "");

/// <summary>One house of a chart drawn by house rather than by sign: its heading and what stands in it.</summary>
public sealed record KundaliReportChartHouse(string Heading, IReadOnlyList<KundaliReportChartLabel> Labels);

/// <summary>
/// One sign chart: the labels to print in each sign's cell (keyed by English sign name) and the sign the first house
/// falls in, which is marked and from which the North Indian layout counts.
/// </summary>
public sealed record KundaliReportChart(
    string Title,
    IReadOnlyDictionary<string, IReadOnlyList<KundaliReportChartLabel>> Labels,
    string? AscendantSign)
{
    /// <summary>The line under the title.</summary>
    public string? Caption { get; init; }

    /// <summary>What marks the first house: the ascendant, or the Moon in a chart counted from the Moon.</summary>
    public string Marker { get; init; } = "Asc";

    /// <summary>Prints the house number beside each sign.</summary>
    public bool Numbered { get; init; }

    /// <summary>Draws the chart by fixed signs (South Indian) whatever the account's chart style is, as the page does:
    /// the values belong to signs and there is no first house to count from.</summary>
    public bool FixedSigns { get; init; }

    /// <summary>When set, the chart is drawn by house 1 to 12, always in the North Indian layout, and the sign labels
    /// are not used: a house here is not a whole sign.</summary>
    public IReadOnlyList<KundaliReportChartHouse>? Houses { get; init; }
}
