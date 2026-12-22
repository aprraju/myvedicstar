using System.Globalization;
using System.Text;
using MyVedicStar.Kundali.Shared;

namespace MyVedicStar.Kundali.Business;

/// <summary>
/// Writes a report plan as a text-only PDF 1.4 document, with no PDF library (api#57 seam, licence-free by construction).
/// </summary>
/// <remarks>
/// <para><b>What the document contains, per the seam's contract.</b> Exactly <see cref="KundaliShortReportPlan.Sections"/>,
/// in plan order; every entry in <see cref="KundaliShortReportPlan.WithheldSections"/> printed as a visible statement;
/// and every selected section that had no content printed as an explicit "no content" sentence rather than omitted.</para>
/// <para><b>Fonts.</b> Only the standard Type 1 fonts Helvetica and Helvetica-Bold with WinAnsi encoding, which every
/// conforming reader provides, so nothing is embedded. Characters outside Latin-1 are transliterated (diacritics removed)
/// or replaced, never dropped silently.</para>
/// <para><b>Deterministic.</b> The output depends only on the plan: no clock read, no random ids.</para>
/// </remarks>
public static class KundaliReportPdfWriter
{
    private const float PageWidth = 595f;   // A4 in points.
    private const float PageHeight = 842f;
    private const float Margin = 50f;
    private const float IndentStep = 12f;
    private const float FooterY = 28f;

    private const string Regular = "F1";
    private const string Bold = "F2";

    /// <summary>Display titles for the closed section set. An unknown id is printed as itself.</summary>
    private static readonly IReadOnlyDictionary<string, string> SectionTitles = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        [KundaliSections.Overview] = "Overview",
        [KundaliSections.Charts] = "Divisional charts",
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

    /// <summary>Renders the plan. Pure.</summary>
    public static byte[] Write(KundaliShortReportPlan plan)
    {
        ArgumentNullException.ThrowIfNull(plan);
        var layout = new Layout();

        layout.Text("Kundali report", Bold, 18f, 0, spaceAfter: 6f);
        if (!string.IsNullOrWhiteSpace(plan.Context?.ProfileName))
            layout.Text("Profile: " + plan.Context!.ProfileName, Regular, 10f, 0);
        layout.Text("Variant: " + plan.Variant, Regular, 10f, 0);
        layout.Text(string.Create(CultureInfo.InvariantCulture, $"Profile revision: {plan.SourceRevision}"),
            Regular, 10f, 0);
        layout.Text("Requested: " + plan.RequestedAtUtc.UtcDateTime.ToString("yyyy-MM-dd HH:mm 'UTC'",
            CultureInfo.InvariantCulture), Regular, 10f, 0);
        layout.Text("Sections in this report: " + string.Join(", ", plan.Sections.Select(TitleOf)), Regular, 10f, 0,
            spaceAfter: 6f);
        layout.Text("Traditional Vedic astrology calculations, for information only. Nothing in this report is a "
            + "guarantee of any outcome or a substitute for professional advice.", Regular, 9f, 0, spaceAfter: 10f);

        if (plan.WithheldSections.Count > 0)
        {
            layout.Text("Not included in this report", Bold, 12f, 0, spaceBefore: 4f, spaceAfter: 2f);
            foreach (var withheld in plan.WithheldSections)
                layout.Text($"- {TitleOf(withheld.Section)}: {withheld.Detail ?? withheld.Code}", Regular, 9f, 1);
            layout.Space(8f);
        }

        foreach (var section in plan.Sections)
        {
            layout.Text(TitleOf(section), Bold, 13f, 0, spaceBefore: 8f, spaceAfter: 3f);
            if (plan.Context is not null && plan.Context.Sections.TryGetValue(section, out var content)
                && content.HasContent)
            {
                foreach (var line in content.Lines)
                    layout.Text(line.Text, Regular, 9f, line.Depth);
            }
            else
            {
                layout.Text("No content was available for this section when the report was generated.", Regular,
                    9f, 0);
            }
        }

        return Serialize(layout.Finish(), plan);
    }

    private static byte[] Serialize(IReadOnlyList<List<Glyph>> pages, KundaliShortReportPlan plan)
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

        for (var index = 0; index < pages.Count; index++)
        {
            var content = PageContent(pages[index], index + 1, pages.Count);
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

    private static byte[] PageContent(IEnumerable<Glyph> glyphs, int pageNumber, int pageCount)
    {
        var content = new MemoryStream();
        void Emit(string text) => content.Write(Encoding.ASCII.GetBytes(text));

        foreach (var glyph in glyphs.Append(new Glyph(Regular, 8f, Margin, FooterY,
                     string.Create(CultureInfo.InvariantCulture, $"MyVedicStar Kundali report - page {pageNumber} of {pageCount}"))))
        {
            Emit(string.Create(CultureInfo.InvariantCulture,
                $"BT /{glyph.Font} {glyph.Size:0.##} Tf 1 0 0 1 {glyph.X:0.##} {glyph.Y:0.##} Tm ("));
            content.Write(EncodeText(glyph.Text));
            Emit(") Tj ET\n");
        }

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

    private sealed record Glyph(string Font, float Size, float X, float Y, string Text);

    /// <summary>Top-down line layout with wrapping and pagination.</summary>
    private sealed class Layout
    {
        private readonly List<List<Glyph>> _pages = [[]];
        private float _y = PageHeight - Margin;

        public void Space(float points) => _y -= points;

        public void Text(string text, string font, float size, int depth, float spaceBefore = 0f, float spaceAfter = 0f)
        {
            _y -= spaceBefore;
            var x = Margin + (Math.Min(depth, 10) * IndentStep);
            // Helvetica averages a little over half an em per character; 0.55 keeps wrapped lines inside the margin.
            var maxChars = Math.Max(20, (int)((PageWidth - Margin - x) / (size * (font == Bold ? 0.6f : 0.55f))));
            var leading = size * 1.3f;
            foreach (var line in Wrap(text, maxChars))
            {
                if (_y - leading < Margin)
                {
                    _pages.Add([]);
                    _y = PageHeight - Margin;
                }

                _y -= leading;
                _pages[^1].Add(new Glyph(font, size, x, _y, line));
            }

            _y -= spaceAfter;
        }

        public IReadOnlyList<List<Glyph>> Finish() => _pages;

        private static IEnumerable<string> Wrap(string text, int maxChars)
        {
            var remaining = text.Trim();
            if (remaining.Length == 0) yield break;
            while (remaining.Length > maxChars)
            {
                var cut = remaining.LastIndexOf(' ', maxChars);
                if (cut <= 0) cut = maxChars;
                yield return remaining[..cut].TrimEnd();
                remaining = remaining[cut..].TrimStart();
            }

            if (remaining.Length > 0) yield return remaining;
        }
    }
}
