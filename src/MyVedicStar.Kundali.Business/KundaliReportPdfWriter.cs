using System.Globalization;
using System.Text;
using MyVedicStar.Kundali.Shared;

namespace MyVedicStar.Kundali.Business;

/// <summary>
/// Writes a report plan as a PDF 1.4 document, with no PDF library (api#57 seam, licence-free by construction).
/// </summary>
/// <remarks>
/// <para><b>Structure.</b> A title page with the contents, then the chapters of every section in plan order. A chapter
/// starts on a new page unless most of the current page is still free. Every page after the first carries a running
/// header and every page a page number. Every entry in <see cref="KundaliShortReportPlan.WithheldSections"/> is stated
/// on the title page, and a selected section that had no content is printed with an explicit "no content" sentence
/// rather than omitted.</para>
/// <para><b>Drawing.</b> Text, filled and stroked rectangles and lines only: tables, label and value pairs, and sign
/// charts in the South Indian layout are built from those.</para>
/// <para><b>Fonts.</b> Only the standard Type 1 fonts Helvetica and Helvetica-Bold with WinAnsi encoding, which every
/// conforming reader provides, so nothing is embedded. Characters outside Latin-1 are transliterated (diacritics removed)
/// or replaced, never dropped silently.</para>
/// <para><b>Deterministic.</b> The output depends only on the plan: no clock read, no random ids.</para>
/// </remarks>
public static class KundaliReportPdfWriter
{
    private const float PageWidth = 595f;   // A4 in points.
    private const float PageHeight = 842f;
    private const float Margin = 45f;
    private const float ContentTop = PageHeight - 62f;
    private const float ContentBottom = 52f;
    private const float ContentWidth = PageWidth - (2 * Margin);
    private const float IndentStep = 12f;

    private const string Regular = "F1";
    private const string Bold = "F2";

    private static readonly Rgb Ink = new(0.13f, 0.11f, 0.10f);
    private static readonly Rgb Muted = new(0.42f, 0.38f, 0.35f);
    private static readonly Rgb Accent = new(0.52f, 0.17f, 0.10f);
    private static readonly Rgb AccentSoft = new(0.96f, 0.92f, 0.86f);
    private static readonly Rgb Zebra = new(0.985f, 0.975f, 0.96f);
    private static readonly Rgb Rule = new(0.80f, 0.74f, 0.67f);
    private static readonly Rgb White = new(1f, 1f, 1f);

    /// <summary>Display titles for the closed section set. An unknown id is printed as itself.</summary>
    private static readonly IReadOnlyDictionary<string, string> SectionTitles = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        [KundaliSections.Overview] = "Overview",
        [KundaliSections.Charts] = "Charts",
        [KundaliSections.Planets] = "Planets",
        [KundaliSections.Dashas] = "Dashas",
        [KundaliSections.Yogas] = "Yogas and doshas",
        [KundaliSections.Ashtakavarga] = "Ashtakavarga",
        [KundaliSections.Bala] = "Shadbala and Bhava Bala",
        [KundaliSections.Transits] = "Transits",
        [KundaliSections.Interpretations] = "Interpretations",
    };

    /// <summary>The title a section is printed under.</summary>
    public static string TitleOf(string section) =>
        SectionTitles.TryGetValue(section, out var title) ? title : section;

    /// <summary>The name of the report a variant produces.</summary>
    public static string ReportTitleOf(string variant) =>
        variant == KundaliReportVariants.Short ? "Summary report" : "Full Kundali report";

    /// <summary>Renders the plan. Pure.</summary>
    public static byte[] Write(KundaliShortReportPlan plan)
    {
        ArgumentNullException.ThrowIfNull(plan);

        var chapters = ChaptersOf(plan);
        var body = new Canvas();
        var chapterPages = new List<int>(chapters.Count);
        var first = true;
        foreach (var chapter in chapters)
        {
            // A chapter opens a page unless most of the current one is still free.
            if (!first && body.Remaining < (ContentTop - ContentBottom) * 0.55f) body.NewPage();
            else if (!first) body.Space(18f);
            first = false;
            chapterPages.Add(body.PageIndex);
            DrawChapter(body, chapter);
        }

        // The front matter's length does not depend on the page numbers it prints, so it is laid out once to count its
        // pages and once more with the real numbers.
        var frontPages = Front(plan, chapters, chapterPages, offset: 1).Pages.Count;
        var front = Front(plan, chapters, chapterPages, offset: frontPages);

        var pages = front.Pages.Concat(body.Pages).ToList();
        return Serialize(pages, plan);
    }

    /// <summary>Every chapter in plan order; a section with no content still gets a chapter that says so.</summary>
    private static IReadOnlyList<KundaliReportChapter> ChaptersOf(KundaliShortReportPlan plan)
    {
        var chapters = new List<KundaliReportChapter>();
        foreach (var section in plan.Sections)
        {
            var content = plan.Context?.Sections.GetValueOrDefault(section);
            var laidOut = content?.Chapters.Where(chapter => chapter.HasContent).ToArray() ?? [];
            if (laidOut.Length > 0)
                chapters.AddRange(laidOut);
            else if (content is { Lines.Count: > 0 })
                chapters.Add(new KundaliReportChapter(TitleOf(section), [new KundaliReportLines(content.Lines)]));
            else
                chapters.Add(new KundaliReportChapter(TitleOf(section),
                [
                    new KundaliReportParagraph(
                        "No content was available for this section when the report was generated.")
                ]));
        }

        return chapters;
    }

    private static Canvas Front(KundaliShortReportPlan plan, IReadOnlyList<KundaliReportChapter> chapters,
        IReadOnlyList<int> chapterPages, int offset)
    {
        var canvas = new Canvas();
        // Title band.
        canvas.FillRect(0, PageHeight - 150f, PageWidth, 150f, Accent);
        canvas.Text(Margin, PageHeight - 78f, Bold, 30f, White, "Kundali");
        canvas.Text(Margin, PageHeight - 104f, Regular, 14f, White, ReportTitleOf(plan.Variant));
        canvas.Text(Margin, PageHeight - 126f, Regular, 9.5f, White, "Vedic birth chart report - MyVedicStar");
        canvas.MoveTo(PageHeight - 178f);

        var facts = new List<KundaliReportFact>();
        if (!string.IsNullOrWhiteSpace(plan.Context?.ProfileName))
            facts.Add(new KundaliReportFact("Prepared for", plan.Context!.ProfileName!));
        facts.Add(new KundaliReportFact("Generated", plan.RequestedAtUtc.UtcDateTime.ToString(
            "d MMMM yyyy, HH:mm 'UTC'", CultureInfo.InvariantCulture)));
        facts.Add(new KundaliReportFact("Profile revision",
            plan.SourceRevision.ToString(CultureInfo.InvariantCulture)));
        DrawFacts(canvas, new KundaliReportFacts(facts));
        canvas.Space(6f);
        DrawParagraph(canvas, "Traditional Vedic astrology calculations, for information only. Nothing in this "
            + "report is a guarantee of any outcome or a substitute for professional advice.", Regular, 8.5f, Muted);

        if (plan.WithheldSections.Count > 0)
        {
            canvas.Space(8f);
            DrawSubheading(canvas, "Not included in this report");
            DrawParagraph(canvas, string.Join(", ", plan.WithheldSections.Select(withheld => TitleOf(withheld.Section)))
                + (plan.Variant == KundaliReportVariants.Short
                    ? ". These are part of the full Kundali report."
                    : "."), Regular, 9f, Ink);
        }

        canvas.Space(14f);
        canvas.Ensure(60f);
        canvas.Text(Margin, canvas.Y - 16f, Bold, 15f, Accent, "Contents");
        canvas.Space(22f);
        canvas.Line(Margin, canvas.Y, PageWidth - Margin, canvas.Y, Accent, 1f);
        canvas.Space(6f);
        for (var index = 0; index < chapters.Count; index++)
        {
            canvas.Ensure(17f);
            var y = canvas.Y - 12f;
            var number = (chapterPages[index] + offset + 1).ToString(CultureInfo.InvariantCulture);
            var title = Fit(chapters[index].Title, Regular, 10.5f, ContentWidth - 60f);
            var titleEnd = Margin + Measure(title, Regular, 10.5f);
            var numberX = PageWidth - Margin - Measure(number, Regular, 10.5f);
            canvas.Text(Margin, y, Regular, 10.5f, Ink, title);
            var dots = (int)((numberX - titleEnd - 12f) / Measure(". ", Regular, 9f));
            if (dots > 0)
                canvas.Text(titleEnd + 6f, y, Regular, 9f, Rule, string.Concat(Enumerable.Repeat(". ", dots)));
            canvas.Text(numberX, y, Regular, 10.5f, Ink, number);
            canvas.Space(17f);
        }

        return canvas;
    }

    // ------------------------------------------------------------------------------------------------ blocks

    private static void DrawChapter(Canvas canvas, KundaliReportChapter chapter)
    {
        canvas.Ensure(70f);
        canvas.Text(Margin, canvas.Y - 17f, Bold, 16f, Accent, chapter.Title);
        canvas.Space(24f);
        canvas.Line(Margin, canvas.Y, PageWidth - Margin, canvas.Y, Accent, 1.2f);
        canvas.Space(10f);
        foreach (var block in chapter.Blocks)
        {
            switch (block)
            {
                case KundaliReportSubheading subheading:
                    canvas.Space(4f);
                    DrawSubheading(canvas, subheading.Text);
                    break;
                case KundaliReportParagraph paragraph:
                    DrawParagraph(canvas, paragraph.Text, Regular, paragraph.Muted ? 8f : 9f,
                        paragraph.Muted ? Muted : Ink);
                    canvas.Space(4f);
                    break;
                case KundaliReportLines lines:
                    foreach (var line in lines.Lines)
                        DrawParagraph(canvas, line.Text, Regular, 8.5f, Ink, Math.Min(line.Depth, 10) * IndentStep);
                    canvas.Space(4f);
                    break;
                case KundaliReportFacts facts:
                    DrawFacts(canvas, facts);
                    canvas.Space(8f);
                    break;
                case KundaliReportTable table:
                    DrawTable(canvas, table);
                    canvas.Space(10f);
                    break;
                case KundaliReportCharts charts:
                    DrawCharts(canvas, charts.Charts);
                    canvas.Space(6f);
                    break;
            }
        }
    }

    private static void DrawSubheading(Canvas canvas, string text)
    {
        canvas.Ensure(40f);
        canvas.Text(Margin, canvas.Y - 11f, Bold, 11f, Accent, text);
        canvas.Space(17f);
    }

    private static void DrawParagraph(Canvas canvas, string text, string font, float size, Rgb color,
        float indent = 0f)
    {
        var leading = size * 1.35f;
        foreach (var line in Wrap(text, font, size, ContentWidth - indent))
        {
            canvas.Ensure(leading);
            canvas.Text(Margin + indent, canvas.Y - size, font, size, color, line);
            canvas.Space(leading);
        }
    }

    /// <summary>Label and value pairs, two to a row, the label in small bold capitals over nothing - a plain grid.</summary>
    private static void DrawFacts(Canvas canvas, KundaliReportFacts facts)
    {
        const float pairWidth = ContentWidth / 2f;
        const float labelWidth = 104f;
        const float size = 9f;
        const float leading = 12f;
        for (var index = 0; index < facts.Facts.Count; index += 2)
        {
            var pair = facts.Facts.Skip(index).Take(2).ToArray();
            var wrapped = pair.Select(fact => Wrap(fact.Value, Regular, size, pairWidth - labelWidth - 10f).ToArray())
                .ToArray();
            var height = (wrapped.Max(lines => lines.Length) * leading) + 4f;
            canvas.Ensure(height);
            var top = canvas.Y;
            for (var column = 0; column < pair.Length; column++)
            {
                var x = Margin + (column * pairWidth);
                canvas.Text(x, top - size, Bold, 8f, Muted, Fit(pair[column].Label, Bold, 8f, labelWidth - 6f));
                for (var line = 0; line < wrapped[column].Length; line++)
                    canvas.Text(x + labelWidth, top - size - (line * leading), Regular, size, Ink,
                        wrapped[column][line]);
            }

            canvas.Space(height);
            canvas.Line(Margin, canvas.Y + 2f, PageWidth - Margin, canvas.Y + 2f, AccentSoft, 0.6f);
        }
    }

    private static void DrawTable(Canvas canvas, KundaliReportTable table)
    {
        var columns = table.Header.Count;
        if (columns == 0) return;
        var relative = table.Widths is { } given && given.Count == columns ? given : Enumerable.Repeat(1f, columns).ToArray();
        var total = relative.Sum();
        var widths = relative.Select(width => ContentWidth * width / total).ToArray();
        var size = columns > 10 ? 7f : 8f;
        var leading = size + 2.4f;
        const float padding = 3f;

        float RowHeight(IReadOnlyList<string[]> cells) => (cells.Max(lines => lines.Length) * leading) + (2 * padding);

        string[][] WrapRow(IReadOnlyList<string> row, string font) => Enumerable.Range(0, columns)
            .Select(column =>
            {
                var lines = Wrap(column < row.Count ? row[column] : string.Empty, font, size,
                    widths[column] - (2 * padding)).ToArray();
                return lines.Length == 0 ? [string.Empty] : lines;
            }).ToArray();

        var header = WrapRow(table.Header, Bold);
        var headerHeight = RowHeight(header);

        void DrawRow(string[][] cells, float height, string font, Rgb? fill)
        {
            var top = canvas.Y;
            if (fill is { } background) canvas.FillRect(Margin, top - height, ContentWidth, height, background);
            var x = Margin;
            for (var column = 0; column < columns; column++)
            {
                for (var line = 0; line < cells[column].Length; line++)
                    canvas.Text(x + padding, top - padding - size - (line * leading) + 1f, font, size, Ink,
                        cells[column][line]);
                x += widths[column];
            }

            canvas.Line(Margin, top - height, PageWidth - Margin, top - height, Rule, 0.4f);
            canvas.Space(height);
        }

        canvas.Ensure(headerHeight + 20f);
        DrawRow(header, headerHeight, Bold, AccentSoft);
        for (var index = 0; index < table.Rows.Count; index++)
        {
            var cells = WrapRow(table.Rows[index], Regular);
            var height = RowHeight(cells);
            if (canvas.Remaining < height)
            {
                canvas.NewPage();
                DrawRow(header, headerHeight, Bold, AccentSoft);
            }

            DrawRow(cells, height, Regular, index % 2 == 1 ? Zebra : null);
        }
    }

    /// <summary>The South Indian chart: the signs fixed in the twelve outer cells of a 4 by 4 grid, Pisces top left.</summary>
    private static readonly (int Row, int Column)[] SignCells =
    [
        (0, 1), (0, 2), (0, 3), (1, 3), (2, 3), (3, 3), (3, 2), (3, 1), (3, 0), (2, 0), (1, 0), (0, 0)
    ];

    private static readonly string[] SignShort =
        ["Ar", "Ta", "Ge", "Cn", "Le", "Vi", "Li", "Sc", "Sg", "Cp", "Aq", "Pi"];

    private static void DrawCharts(Canvas canvas, IReadOnlyList<KundaliReportChart> charts)
    {
        const float gap = 25f;
        const float size = (ContentWidth - gap) / 2f;
        for (var index = 0; index < charts.Count; index += 2)
        {
            var row = charts.Skip(index).Take(2).ToArray();
            canvas.Ensure(size + 8f);
            var top = canvas.Y;
            var x = row.Length == 1 ? Margin + ((ContentWidth - size) / 2f) : Margin;
            foreach (var chart in row)
            {
                DrawChart(canvas, chart, x, top - size, size);
                x += size + gap;
            }

            canvas.Space(size + 12f);
        }
    }

    private static void DrawChart(Canvas canvas, KundaliReportChart chart, float x, float y, float size)
    {
        var cell = size / 4f;
        canvas.FillRect(x + cell, y + cell, 2 * cell, 2 * cell, Zebra);
        canvas.StrokeRect(x, y, size, size, Accent, 1f);
        canvas.Line(x, y + cell, x + size, y + cell, Accent, 0.6f);
        canvas.Line(x, y + (3 * cell), x + size, y + (3 * cell), Accent, 0.6f);
        canvas.Line(x + cell, y, x + cell, y + size, Accent, 0.6f);
        canvas.Line(x + (3 * cell), y, x + (3 * cell), y + size, Accent, 0.6f);
        canvas.Line(x, y + (2 * cell), x + cell, y + (2 * cell), Accent, 0.6f);
        canvas.Line(x + (3 * cell), y + (2 * cell), x + size, y + (2 * cell), Accent, 0.6f);
        canvas.Line(x + (2 * cell), y, x + (2 * cell), y + cell, Accent, 0.6f);
        canvas.Line(x + (2 * cell), y + (3 * cell), x + (2 * cell), y + size, Accent, 0.6f);

        var titleLines = Wrap(chart.Title, Bold, 10f, (2 * cell) - 12f).ToArray();
        var titleTop = y + (2 * cell) + (titleLines.Length * 6.5f);
        for (var line = 0; line < titleLines.Length; line++)
        {
            var width = Measure(titleLines[line], Bold, 10f);
            canvas.Text(x + (2 * cell) - (width / 2f), titleTop - 10f - (line * 13f), Bold, 10f, Accent,
                titleLines[line]);
        }

        var signs = KundaliSigns.All;
        for (var sign = 0; sign < 12; sign++)
        {
            var (row, column) = SignCells[sign];
            var left = x + (column * cell);
            var top = y + size - (row * cell);
            var label = SignShort[sign];
            canvas.Text(left + cell - 3f - Measure(label, Regular, 6.5f), top - 8f, Regular, 6.5f, Muted, label);

            var labels = new List<(string Text, string Font, Rgb Color)>();
            if (string.Equals(chart.AscendantSign, signs[sign], StringComparison.Ordinal))
            {
                canvas.Line(left, top - 13f, left + 13f, top, Accent, 0.8f);
                labels.Add(("Asc", Bold, Accent));
            }

            labels.AddRange((chart.Labels.GetValueOrDefault(signs[sign]) ?? [])
                .Select(text => (text, Regular, Ink)));
            DrawCellLabels(canvas, labels, left, top, cell);
        }
    }

    private static void DrawCellLabels(Canvas canvas, List<(string Text, string Font, Rgb Color)> labels, float left,
        float top, float cell)
    {
        if (labels.Count == 0) return;
        var available = cell - 8f;
        foreach (var size in new[] { 8f, 7f, 6f, 5f })
        {
            // Pack labels into lines that fit the cell width, then check the lines fit its height.
            var lines = new List<List<(string Text, string Font, Rgb Color)>> { new() };
            var width = 0f;
            foreach (var label in labels)
            {
                var labelWidth = Measure(label.Text, label.Font, size);
                if (lines[^1].Count > 0 && width + (size * 0.6f) + labelWidth > available)
                {
                    lines.Add([]);
                    width = 0f;
                }

                width += (lines[^1].Count > 0 ? size * 0.6f : 0f) + labelWidth;
                lines[^1].Add(label);
            }

            var leading = size + 1.6f;
            if (lines.Count * leading > cell - 14f && size > 5f) continue;
            var baseline = top - 12f - size;
            foreach (var line in lines)
            {
                var x = left + 4f;
                foreach (var (text, font, color) in line)
                {
                    canvas.Text(x, baseline, font, size, color, text);
                    x += Measure(text, font, size) + (size * 0.6f);
                }

                baseline -= leading;
            }

            return;
        }
    }

    // ---------------------------------------------------------------------------------------------- text

    /// <summary>Helvetica advance widths (1/1000 em) for ASCII 32 to 126, from the standard font metrics.</summary>
    private static readonly short[] HelveticaWidths =
    [
        278, 278, 355, 556, 556, 889, 667, 191, 333, 333, 389, 584, 278, 333, 278, 278,
        556, 556, 556, 556, 556, 556, 556, 556, 556, 556, 278, 278, 584, 584, 584, 556,
        1015, 667, 667, 722, 722, 667, 611, 778, 722, 278, 500, 667, 556, 833, 722, 778,
        667, 778, 722, 667, 611, 722, 667, 944, 667, 667, 611, 278, 278, 278, 469, 556,
        333, 556, 556, 500, 556, 556, 278, 556, 556, 222, 222, 500, 222, 833, 556, 556,
        556, 556, 333, 500, 278, 556, 500, 722, 500, 500, 500, 334, 260, 334, 584
    ];

    private static float Measure(string text, string font, float size)
    {
        var units = 0f;
        foreach (var character in Transliterate(text))
        {
            units += character switch
            {
                >= ' ' and <= '~' => HelveticaWidths[character - ' '],
                '\u00B0' => 400,
                _ => 556
            };
        }

        // Helvetica-Bold runs about 6% wider than the regular face.
        return units * size / 1000f * (font == Bold ? 1.06f : 1f);
    }

    /// <summary>Shortens text to fit a width, marking the cut.</summary>
    private static string Fit(string text, string font, float size, float width)
    {
        if (Measure(text, font, size) <= width) return text;
        var cut = text;
        while (cut.Length > 1 && Measure(cut + "...", font, size) > width) cut = cut[..^1];
        return cut.TrimEnd() + "...";
    }

    private static IEnumerable<string> Wrap(string text, string font, float size, float width)
    {
        var words = text.Trim().Split(' ', StringSplitOptions.RemoveEmptyEntries);
        var line = new StringBuilder();
        foreach (var word in words)
        {
            var candidate = line.Length == 0 ? word : line + " " + word;
            if (Measure(candidate, font, size) <= width)
            {
                line.Clear().Append(candidate);
                continue;
            }

            if (line.Length > 0) yield return line.ToString();
            line.Clear();
            // A single word wider than the column is cut rather than allowed to overflow into the next one.
            var rest = word;
            while (Measure(rest, font, size) > width && rest.Length > 1)
            {
                var take = rest.Length - 1;
                while (take > 1 && Measure(rest[..take], font, size) > width) take--;
                yield return rest[..take];
                rest = rest[take..];
            }

            line.Append(rest);
        }

        if (line.Length > 0) yield return line.ToString();
    }

    // ----------------------------------------------------------------------------------------- serialisation

    private static byte[] Serialize(IReadOnlyList<List<string>> pages, KundaliShortReportPlan plan)
    {
        var output = new MemoryStream();
        var offsets = new List<long>();

        void Emit(string text) => output.Write(Encoding.ASCII.GetBytes(text));
        void BeginObject()
        {
            offsets.Add(output.Position);
            Emit(string.Create(CultureInfo.InvariantCulture, $"{offsets.Count} 0 obj\n"));
        }

        Emit("%PDF-1.4\n");
        output.Write([0x25, 0xE2, 0xE3, 0xCF, 0xD3, 0x0A]); // Binary marker comment.

        const int fixedObjects = 5; // Catalog, Pages, F1, F2, Info.
        var pageIds = Enumerable.Range(0, pages.Count).Select(index => fixedObjects + 1 + (index * 2)).ToArray();

        BeginObject();
        Emit("<< /Type /Catalog /Pages 2 0 R >>\nendobj\n");
        BeginObject();
        Emit("<< /Type /Pages /Kids [" + string.Join(' ', pageIds.Select(id => $"{id} 0 R")) + "] /Count "
            + pages.Count.ToString(CultureInfo.InvariantCulture) + " >>\nendobj\n");
        BeginObject();
        Emit("<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica /Encoding /WinAnsiEncoding >>\nendobj\n");
        BeginObject();
        Emit("<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica-Bold /Encoding /WinAnsiEncoding >>\nendobj\n");
        BeginObject();
        Emit("<< /Title (Kundali report) /Producer (MyVedicStar) /CreationDate (D:"
            + plan.RequestedAtUtc.UtcDateTime.ToString("yyyyMMddHHmmss", CultureInfo.InvariantCulture)
            + "Z) >>\nendobj\n");

        var runningTitle = "Kundali - " + ReportTitleOf(plan.Variant);
        var name = plan.Context?.ProfileName;
        for (var index = 0; index < pages.Count; index++)
        {
            var content = PageContent(pages[index], index, pages.Count, runningTitle, name);
            BeginObject();
            Emit(string.Create(CultureInfo.InvariantCulture,
                $"<< /Type /Page /Parent 2 0 R /MediaBox [0 0 {PageWidth:0} {PageHeight:0}] "
                + $"/Resources << /Font << /{Regular} 3 0 R /{Bold} 4 0 R >> >> /Contents {pageIds[index] + 1} 0 R >>\nendobj\n"));
            BeginObject();
            Emit(string.Create(CultureInfo.InvariantCulture, $"<< /Length {content.Length} >>\nstream\n"));
            output.Write(content);
            Emit("\nendstream\nendobj\n");
        }

        var xref = output.Position;
        Emit(string.Create(CultureInfo.InvariantCulture, $"xref\n0 {offsets.Count + 1}\n0000000000 65535 f \n"));
        foreach (var offset in offsets)
            Emit(string.Create(CultureInfo.InvariantCulture, $"{offset:D10} 00000 n \n"));
        Emit(string.Create(CultureInfo.InvariantCulture,
            $"trailer\n<< /Size {offsets.Count + 1} /Root 1 0 R /Info 5 0 R >>\nstartxref\n{xref}\n%%EOF\n"));
        return output.ToArray();
    }

    private static byte[] PageContent(IEnumerable<string> operations, int index, int pageCount, string runningTitle,
        string? profileName)
    {
        var page = new Canvas();
        page.Pages[0].AddRange(operations);
        if (index > 0)
        {
            page.Text(Margin, PageHeight - 34f, Bold, 8f, Accent, runningTitle);
            if (!string.IsNullOrWhiteSpace(profileName))
            {
                var name = Fit(profileName, Regular, 8f, 220f);
                page.Text(PageWidth - Margin - Measure(name, Regular, 8f), PageHeight - 34f, Regular, 8f, Muted, name);
            }

            page.Line(Margin, PageHeight - 40f, PageWidth - Margin, PageHeight - 40f, Rule, 0.5f);
        }

        var number = string.Create(CultureInfo.InvariantCulture, $"Page {index + 1} of {pageCount}");
        page.Text((PageWidth - Measure(number, Regular, 8f)) / 2f, 26f, Regular, 8f, Muted, number);

        var content = new MemoryStream();
        foreach (var operation in page.Pages[0])
            content.Write(Encoding.Latin1.GetBytes(operation));
        return content.ToArray();
    }

    /// <summary>WinAnsi bytes for a PDF literal string: escapes delimiters, transliterates outside Latin-1.</summary>
    internal static byte[] EncodeText(string text)
    {
        var bytes = new List<byte>(text.Length);
        foreach (var character in Transliterate(text))
        {
            switch (character)
            {
                case '(' or ')' or '\\':
                    bytes.Add((byte)'\\');
                    bytes.Add((byte)character);
                    break;
                case < ' ':
                    bytes.Add((byte)' ');
                    break;
                case <= '~':
                    bytes.Add((byte)character);
                    break;
                default:
                    // Octal escape keeps the content stream 7-bit; Latin-1 160-255 coincides with WinAnsi.
                    foreach (var digit in "\\" + Convert.ToString(character, 8).PadLeft(3, '0'))
                        bytes.Add((byte)digit);
                    break;
            }
        }

        return bytes.ToArray();
    }

    private static string Transliterate(string text)
    {
        var builder = new StringBuilder(text.Length);
        foreach (var character in text)
        {
            if (character is (>= ' ' and <= '~') or (>= '\u00A0' and <= '\u00FF'))
            {
                builder.Append(character);
                continue;
            }

            var mapped = character switch
            {
                '\u2013' or '\u2014' or '\u2212' => "-",
                '\u2018' or '\u2019' => "'",
                '\u201C' or '\u201D' => "\"",
                '\u2022' => "*",
                '\u2026' => "...",
                '\t' or '\n' or '\r' => " ",
                _ => null
            };
            if (mapped is null)
            {
                // Strip combining marks: "ā" becomes "a" rather than "?".
                var stripped = new string(character.ToString().Normalize(NormalizationForm.FormD)
                    .Where(part => CharUnicodeInfo.GetUnicodeCategory(part) != UnicodeCategory.NonSpacingMark)
                    .ToArray());
                mapped = stripped.Length > 0 && stripped.All(part => part is >= ' ' and <= '\u00FF') ? stripped : "?";
            }

            builder.Append(mapped);
        }

        return builder.ToString();
    }

    private readonly record struct Rgb(float R, float G, float B)
    {
        public string Fill => string.Create(CultureInfo.InvariantCulture, $"{R:0.###} {G:0.###} {B:0.###} rg");
        public string Stroke => string.Create(CultureInfo.InvariantCulture, $"{R:0.###} {G:0.###} {B:0.###} RG");
    }

    /// <summary>Pages of drawing operations and a top-down cursor with pagination.</summary>
    private sealed class Canvas
    {
        public List<List<string>> Pages { get; } = [[]];

        public float Y { get; private set; } = ContentTop;

        public int PageIndex => Pages.Count - 1;

        public float Remaining => Y - ContentBottom;

        public void NewPage()
        {
            Pages.Add([]);
            Y = ContentTop;
        }

        public void Space(float points) => Y -= points;

        public void MoveTo(float y) => Y = y;

        /// <summary>Starts a new page unless <paramref name="height"/> still fits on this one.</summary>
        public void Ensure(float height)
        {
            if (Y - height < ContentBottom && Y < ContentTop) NewPage();
        }

        public void Text(float x, float y, string font, float size, Rgb color, string text)
        {
            if (string.IsNullOrEmpty(text)) return;
            Pages[^1].Add(string.Create(CultureInfo.InvariantCulture,
                $"BT {color.Fill} /{font} {size:0.##} Tf 1 0 0 1 {x:0.##} {y:0.##} Tm (")
                + Encoding.Latin1.GetString(EncodeText(text)) + ") Tj ET\n");
        }

        public void FillRect(float x, float y, float width, float height, Rgb color) =>
            Pages[^1].Add(string.Create(CultureInfo.InvariantCulture,
                $"q {color.Fill} {x:0.##} {y:0.##} {width:0.##} {height:0.##} re f Q\n"));

        public void StrokeRect(float x, float y, float width, float height, Rgb color, float lineWidth) =>
            Pages[^1].Add(string.Create(CultureInfo.InvariantCulture,
                $"q {color.Stroke} {lineWidth:0.##} w {x:0.##} {y:0.##} {width:0.##} {height:0.##} re S Q\n"));

        public void Line(float x1, float y1, float x2, float y2, Rgb color, float lineWidth) =>
            Pages[^1].Add(string.Create(CultureInfo.InvariantCulture,
                $"q {color.Stroke} {lineWidth:0.##} w {x1:0.##} {y1:0.##} m {x2:0.##} {y2:0.##} l S Q\n"));
    }
}
