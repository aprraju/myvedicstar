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
/// <para><b>Drawing.</b> Text, filled shapes and lines only: tables, label and value pairs, and sign charts in the
/// account's style (<see cref="KundaliReportChartLayout"/>) are built from those.</para>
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
        [KundaliSections.Interpretations] = "AI predictions and remedies",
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
            DrawChapter(body, chapter, plan.Context?.ChartStyle ?? KundaliReportChartLayout.SouthIndian);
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

        // Predictions are not in the full report either, so they are announced rather than listed as left out.
        var withheldSections = plan.WithheldSections
            .Where(withheld => withheld.Section != KundaliSections.Interpretations).ToArray();
        if (withheldSections.Length > 0)
        {
            canvas.Space(8f);
            DrawSubheading(canvas, "Not included in this report");
            DrawParagraph(canvas, string.Join(", ", withheldSections.Select(withheld => TitleOf(withheld.Section)))
                + (plan.Variant == KundaliReportVariants.Short
                    ? ". These are part of the full Kundali report."
                    : "."), Regular, 9f, Ink);
        }

        if (withheldSections.Length < plan.WithheldSections.Count)
        {
            canvas.Space(4f);
            DrawParagraph(canvas, KundaliReportComposer.ComingSoonText, Regular, 9f, Ink);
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

    private static void DrawChapter(Canvas canvas, KundaliReportChapter chapter, string chartStyle)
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
                    DrawCharts(canvas, charts.Charts, chartStyle);
                    canvas.Space(6f);
                    break;
            }
        }
    }

    private static void DrawSubheading(Canvas canvas, string text)
    {
        canvas.Ensure(70f); // Room for the first rows of what it introduces.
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

    private const float ChartGap = 25f;
    private const float ChartSize = (ContentWidth - ChartGap) / 2f;

    /// <summary>Charts two to a row, each with its title and caption above it.</summary>
    private static void DrawCharts(Canvas canvas, IReadOnlyList<KundaliReportChart> charts, string style)
    {
        const float titleLeading = 12f;
        const float captionLeading = 9.5f;
        for (var index = 0; index < charts.Count; index += 2)
        {
            var row = charts.Skip(index).Take(2).Select(chart => (Chart: chart,
                Title: Wrap(chart.Title, Bold, 9.5f, ChartSize).ToArray(),
                Caption: Wrap(chart.Caption ?? string.Empty, Regular, 7.5f, ChartSize).ToArray())).ToArray();
            var heading = row.Max(item => (item.Title.Length * titleLeading) + (item.Caption.Length * captionLeading))
                + 4f;
            canvas.Ensure(heading + ChartSize + 4f);
            var top = canvas.Y;
            var x = row.Length == 1 ? Margin + ((ContentWidth - ChartSize) / 2f) : Margin;
            foreach (var (chart, title, caption) in row)
            {
                var y = top;
                foreach (var line in title)
                {
                    canvas.Text(x, y - 9.5f, Bold, 9.5f, Accent, line);
                    y -= titleLeading;
                }

                foreach (var line in caption)
                {
                    canvas.Text(x, y - 7.5f, Regular, 7.5f, Muted, line);
                    y -= captionLeading;
                }

                DrawChart(canvas, chart, style, x, top - heading);
                x += ChartSize + ChartGap;
            }

            canvas.Space(heading + ChartSize + 12f);
        }
    }

    private readonly record struct ChartLine(float Offset, string Font, float Scale, Rgb Color,
        IReadOnlyList<KundaliReportChartLabel> Labels);

    private static void DrawChart(Canvas canvas, KundaliReportChart chart, string style, float x, float top)
    {
        var signs = KundaliSigns.All.ToList();
        var first = chart.AscendantSign is { } ascendant ? signs.IndexOf(ascendant) : -1;
        var byHouse = chart.Houses is not null;
        var layout = byHouse ? KundaliReportChartLayout.NorthIndian
            : chart.FixedSigns ? KundaliReportChartLayout.SouthIndian : style;
        foreach (var cell in KundaliReportChartLayout.For(layout))
        {
            string heading;
            string? marker;
            IReadOnlyList<KundaliReportChartLabel> labels;
            if (byHouse)
            {
                var house = chart.Houses!.ElementAtOrDefault(cell.Number - 1);
                heading = house?.Heading ?? string.Empty;
                marker = cell.Number.ToString(CultureInfo.InvariantCulture);
                labels = house?.Labels ?? [];
            }
            else
            {
                // North Indian cells are houses, counted from the marked sign; the other layouts fix the signs.
                var sign = layout == KundaliReportChartLayout.NorthIndian
                    ? (Math.Max(first, 0) + cell.Number - 1) % 12
                    : cell.Number - 1;
                heading = signs[sign] + (chart.Numbered && first >= 0
                    ? string.Create(CultureInfo.InvariantCulture, $" {((sign - first + 12) % 12) + 1}")
                    : string.Empty);
                marker = sign == first ? chart.Marker : null;
                labels = chart.Labels.GetValueOrDefault(signs[sign]) ?? [];
                if (sign == first) canvas.FillPolygon(Place(cell.Points), AccentSoft);
            }

            canvas.StrokePolygon(Place(cell.Points), Accent, 0.6f);
            DrawCell(canvas, cell, marker, heading, labels, x, top);
        }

        (float X, float Y)[] Place(IReadOnlyList<(float X, float Y)> points) =>
            points.Select(point => (x + (point.X * ChartSize / 100f), top - (point.Y * ChartSize / 100f))).ToArray();
    }

    /// <summary>
    /// The marker, the sign and the planets of one cell, centred. The largest text that stays inside the cell's outline
    /// is used, moving the block towards the wide side of a triangle when it is crowded.
    /// </summary>
    private static void DrawCell(Canvas canvas, KundaliReportChartLayout.Cell cell, string? marker, string heading,
        IReadOnlyList<KundaliReportChartLabel> labels, float x, float top)
    {
        const float unit = ChartSize / 100f;
        var chosen = (Lines: Lines(5f, 3), Size: 5f, Shift: 0f);
        foreach (var size in new[] { 8f, 7.5f, 7f, 6.5f, 6f, 5.5f, 5f, 4.5f })
        {
            var found = false;
            foreach (var perLine in new[] { 2, 3 })
            {
                var lines = Lines(size, perLine);
                var shifts = Enumerable.Range(0, 25).Select(step => (step % 2 == 0 ? 1 : -1) * ((step + 1) / 2) * 1f);
                foreach (var shift in shifts.Where(shift => lines.All(line => Fits(line, size, shift))))
                {
                    chosen = (lines, size, shift);
                    found = true;
                    break;
                }

                if (found) break;
            }

            if (found) break;
        }

        foreach (var line in chosen.Lines)
        {
            var size = chosen.Size * line.Scale;
            var cursor = x + (cell.X * unit) - (Width(line, chosen.Size) / 2f);
            var baseline = top - ((cell.Y + chosen.Shift) * unit) - line.Offset;
            foreach (var label in line.Labels)
            {
                canvas.Text(cursor, baseline, line.Font, size, line.Color, label.Text);
                cursor += Measure(label.Text, line.Font, size);
                canvas.Text(cursor + 0.4f, baseline + (size * 0.35f), line.Font, size * 0.68f, Accent, label.Note);
                cursor += NoteWidth(label, line.Font, size) + (size * 0.45f);
            }
        }

        // Offsets are points below the cell's anchor, where the sign is written.
        List<ChartLine> Lines(float size, int perLine)
        {
            var leading = size + 1.6f;
            var lines = new List<ChartLine>();
            if (marker is not null)
                lines.Add(new ChartLine(-leading, Bold, 0.9f, Accent, [new KundaliReportChartLabel(marker)]));
            lines.Add(new ChartLine(0f, Regular, 0.85f, Muted, [new KundaliReportChartLabel(heading)]));
            lines.AddRange(labels.Chunk(perLine)
                .Select((chunk, row) => new ChartLine((row + 1) * leading, Regular, 1f, Ink, chunk)));
            return lines;
        }

        bool Fits(ChartLine line, float size, float shift)
        {
            var half = (Width(line, size) / 2f / unit) + 0.7f;
            var baseline = cell.Y + shift + (line.Offset / unit);
            return Inside(cell.X - half, baseline + 0.6f) && Inside(cell.X + half, baseline + 0.6f)
                && Inside(cell.X - half, baseline - (size * 0.8f / unit))
                && Inside(cell.X + half, baseline - (size * 0.8f / unit));
        }

        // The cells are convex: a point is inside when it lies on the same side of every edge.
        bool Inside(float px, float py)
        {
            var positive = false;
            var negative = false;
            for (var index = 0; index < cell.Points.Count; index++)
            {
                var (ax, ay) = cell.Points[index];
                var (bx, by) = cell.Points[(index + 1) % cell.Points.Count];
                var side = ((bx - ax) * (py - ay)) - ((by - ay) * (px - ax));
                positive |= side > 0;
                negative |= side < 0;
            }

            return !(positive && negative);
        }

        static float NoteWidth(KundaliReportChartLabel label, string font, float size) =>
            label.Note.Length == 0 ? 0f : Measure(label.Note, font, size * 0.68f) + 0.4f;

        static float Width(ChartLine line, float size) => line.Labels.Sum(label =>
                Measure(label.Text, line.Font, size * line.Scale) + NoteWidth(label, line.Font, size * line.Scale))
            + ((line.Labels.Count - 1) * size * line.Scale * 0.45f);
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
                '\u2032' => "'",
                '\u2033' => "\"",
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

        public void FillPolygon(IReadOnlyList<(float X, float Y)> points, Rgb color) =>
            Pages[^1].Add($"q {color.Fill} {Path(points)} h f Q\n");

        public void StrokePolygon(IReadOnlyList<(float X, float Y)> points, Rgb color, float lineWidth) =>
            Pages[^1].Add(string.Create(CultureInfo.InvariantCulture,
                $"q {color.Stroke} {lineWidth:0.##} w {Path(points)} h S Q\n"));

        private static string Path(IReadOnlyList<(float X, float Y)> points) => string.Join(' ', points.Select(
            (point, index) => string.Create(CultureInfo.InvariantCulture,
                $"{point.X:0.##} {point.Y:0.##} {(index == 0 ? "m" : "l")}")));

        public void Line(float x1, float y1, float x2, float y2, Rgb color, float lineWidth) =>
            Pages[^1].Add(string.Create(CultureInfo.InvariantCulture,
                $"q {color.Stroke} {lineWidth:0.##} w {x1:0.##} {y1:0.##} m {x2:0.##} {y2:0.##} l S Q\n"));
    }
}
