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

/// <summary>Charts drawn in the South Indian style, two to a row.</summary>
public sealed record KundaliReportCharts(IReadOnlyList<KundaliReportChart> Charts) : KundaliReportBlock;

/// <summary>
/// One sign chart: the labels to print in each sign's cell (keyed by English sign name) and the sign the Lagna falls
/// in, which is marked.
/// </summary>
public sealed record KundaliReportChart(
    string Title,
    IReadOnlyDictionary<string, IReadOnlyList<string>> Labels,
    string? AscendantSign);
