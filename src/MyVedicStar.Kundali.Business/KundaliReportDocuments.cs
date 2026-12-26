using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using MyVedicStar.Kundali.Shared;

namespace MyVedicStar.Kundali.Business;

/// <summary>
/// KUN-17 storage for rendered report documents. A port so Business never sees a storage SDK, and so the download route
/// streams through the API instead of handing the browser a storage URL.
/// </summary>
/// <remarks>
/// <para><b>References are server-built, never client-supplied.</b> A reference is written by the byte producer and
/// read back from the owner-scoped report row, so a caller cannot name a document by path. Ownership is proved by the
/// row lookup before this store is touched.</para>
/// <para><b>Why streamed, not a SAS URL.</b> The production storage account is Entra-only (shared keys disabled) and
/// its firewall admits only the Container Apps subnet, so a browser could not fetch a blob URL even with a
/// user-delegation SAS. Streaming through the API also keeps the lease check and the ownership check on every
/// download, which a pre-signed URL would bypass.</para>
/// </remarks>
public interface IKundaliReportDocumentStore
{
    /// <summary>True when documents can be stored on this host. False makes report generation report
    /// <c>renderer-unavailable</c> rather than producing a document nothing can serve.</summary>
    bool IsAvailable { get; }

    /// <summary>Writes (or overwrites) the document at <paramref name="reference"/>.</summary>
    Task SaveAsync(string reference, ReadOnlyMemory<byte> content, string contentType, CancellationToken token);

    /// <summary>Opens the document, or returns null when nothing is stored at <paramref name="reference"/>.</summary>
    Task<KundaliReportDocument?> OpenAsync(string reference, CancellationToken token);

    /// <summary>Removes the document if it exists. Deleting a missing document is not an error.</summary>
    Task DeleteAsync(string reference, CancellationToken token);

    /// <summary>Removes every document in <paramref name="folder"/>, which ends with a slash. An empty folder is not an
    /// error.</summary>
    Task DeleteFolderAsync(string folder, CancellationToken token);
}

/// <summary>The fallback when composition supplies no document storage: stores nothing, and says so.</summary>
internal sealed class UnconfiguredReportDocumentStore : IKundaliReportDocumentStore
{
    public bool IsAvailable => false;

    public Task SaveAsync(string reference, ReadOnlyMemory<byte> content, string contentType,
        CancellationToken token) =>
        throw new KundaliReportRenderingUnavailableException("No Kundali report document storage is configured.");

    public Task<KundaliReportDocument?> OpenAsync(string reference, CancellationToken token) =>
        Task.FromResult<KundaliReportDocument?>(null);

    // Nothing was ever stored here, so there is nothing to remove.
    public Task DeleteAsync(string reference, CancellationToken token) => Task.CompletedTask;

    public Task DeleteFolderAsync(string folder, CancellationToken token) => Task.CompletedTask;
}

/// <summary>
/// The byte producer this host composes (api#57 seam): renders the plan to PDF with the dependency-free
/// <see cref="KundaliReportPdfWriter"/> and stores it through <see cref="IKundaliReportDocumentStore"/>.
/// </summary>
/// <remarks>
/// <para><b>No PDF library.</b> The seam's licence-review concern is met by not taking a dependency: the writer emits
/// a text-only PDF 1.4 with the standard Helvetica fonts, which every reader ships, so there is no package, no licence
/// and no supply-chain entry to review.</para>
/// <para><b>Deterministic.</b> The document is a pure function of the plan (its content and request instant), so
/// re-rendering the same report produces the same bytes.</para>
/// </remarks>
public sealed class KundaliStoredPdfReportBytes : KundaliReportPdfBytes
{
    private readonly IKundaliReportDocumentStore _documents;

    public KundaliStoredPdfReportBytes(IKundaliReportDocumentStore documents)
    {
        ArgumentNullException.ThrowIfNull(documents);
        _documents = documents;
    }

    /// <summary>
    /// The layout generation, carried in every document name. Raised whenever the document's content or design changes,
    /// so documents written by an earlier layout are recognised and rendered again.
    /// </summary>
    internal const string LayoutVersion = "v3";

    /// <inheritdoc />
    public override bool CanProduceBytes => _documents.IsAvailable;

    /// <inheritdoc />
    public override bool IsCurrent(string documentReference) =>
        documentReference.EndsWith($".{LayoutVersion}.pdf", StringComparison.Ordinal);

    /// <inheritdoc />
    public override async Task<string> ProduceAsync(KundaliShortReportPlan plan, CancellationToken token)
    {
        ArgumentNullException.ThrowIfNull(plan);
        var bytes = KundaliReportPdfWriter.Write(plan);
        var reference = DocumentReferenceFor(plan);
        await _documents.SaveAsync(reference, bytes, KundaliReportDocumentFormats.PdfContentType, token)
            .ConfigureAwait(false);
        return reference;
    }

    /// <summary>
    /// Where a report's document lives. One reference per report id, so re-rendering a report overwrites its document
    /// instead of orphaning the previous one; a plan without a report id (a direct renderer call) gets a unique name.
    /// </summary>
    internal static string DocumentReferenceFor(KundaliShortReportPlan plan)
    {
        var name = plan.Context?.ReportId is { } reportId && reportId != Guid.Empty ? reportId : Guid.NewGuid();
        return ReferenceFor(plan.AccountId, plan.ProfileId, name);
    }

    /// <summary>The document that is written for this report.</summary>
    internal static string ReferenceFor(Guid accountId, Guid profileId, Guid reportId) =>
        string.Create(CultureInfo.InvariantCulture, $"{FolderFor(accountId, profileId)}{reportId:N}.{LayoutVersion}.pdf");

    /// <summary>The folder with every document of one profile, whatever its layout version.</summary>
    internal static string FolderFor(Guid accountId, Guid profileId) =>
        string.Create(CultureInfo.InvariantCulture, $"kundali-reports/{accountId:N}/{profileId:N}/");
}

/// <summary>One printable line of a report section. <paramref name="Depth"/> is the indentation level.</summary>
public sealed record KundaliReportLine(int Depth, string Text);

/// <summary>
/// The printable content of one report section: laid-out chapters when the section has a dedicated layout, otherwise
/// the record flattened to lines.
/// </summary>
public sealed record KundaliReportSectionContent(string Section, IReadOnlyList<KundaliReportLine> Lines)
{
    /// <summary>The section's chapters, in document order. Empty when the section is printed as lines.</summary>
    public IReadOnlyList<KundaliReportChapter> Chapters { get; init; } = [];

    /// <summary>True when the section produced something to print.</summary>
    public bool HasContent => Lines.Count > 0 || Chapters.Any(chapter => chapter.HasContent);
}

/// <summary>
/// What a renderer needs beyond the request: which report it is producing, whose profile it describes, and the content
/// of every section the facade could read.
/// </summary>
/// <param name="ReportId">The report row being produced; names the stored document.</param>
/// <param name="ProfileName">The profile's display name for the document header, or null when it has none.</param>
/// <param name="Sections">Content by section id. A selected section that is missing or has no lines is reported as
/// <c>section-empty</c> and printed as an explicit "no content" statement.</param>
public sealed record KundaliReportRenderContext(
    Guid ReportId,
    string? ProfileName,
    IReadOnlyDictionary<string, KundaliReportSectionContent> Sections)
{
    /// <summary>The account's chart style, in which every chart of the report is drawn.</summary>
    public string ChartStyle { get; init; } = KundaliReportChartLayout.SouthIndian;

    /// <summary>True when the section has printable content.</summary>
    public bool HasContent(string section) =>
        Sections.TryGetValue(section, out var content) && content.HasContent;
}

/// <summary>
/// Flattens a section's business record into printable lines. Generic on purpose: the sections are owned by other
/// stories and change shape, and a per-section formatter would silently drop every field added after it was written.
/// </summary>
/// <remarks>
/// <para>The record is serialised with the same camel-case names the API publishes, then walked: scalars become
/// <c>Label: value</c>, objects nest one level deeper, arrays of flat objects become one line per item. Nulls and empty
/// collections are omitted, so "not computed" stays visible through the section's own status and reason fields rather
/// than as a column of blanks.</para>
/// <para>Bounded: a section prints at most <see cref="MaxLinesPerSection"/> lines and then states how many were left
/// out, so one very long dasha timeline cannot make a document unbounded.</para>
/// </remarks>
public static class KundaliReportSectionFormatter
{
    /// <summary>Upper bound on printed lines per section.</summary>
    public const int MaxLinesPerSection = 1500;

    private const int MaxDepth = 8;

    private static readonly JsonSerializerOptions Json = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        ReferenceHandler = ReferenceHandler.IgnoreCycles,
        Converters = { new JsonStringEnumConverter() },
    };

    /// <summary>Formats a section record. Returns no lines for null or for a record with nothing printable.</summary>
    public static IReadOnlyList<KundaliReportLine> Format(object? section)
    {
        if (section is null) return [];
        using var document = JsonDocument.Parse(JsonSerializer.SerializeToUtf8Bytes(section, section.GetType(), Json));
        var lines = new List<KundaliReportLine>();
        Walk(document.RootElement, 0, null, lines);
        if (lines.Count <= MaxLinesPerSection) return lines;

        var omitted = lines.Count - MaxLinesPerSection;
        var bounded = lines.Take(MaxLinesPerSection).ToList();
        bounded.Add(new KundaliReportLine(0,
            string.Create(CultureInfo.InvariantCulture, $"({omitted} further lines omitted from this section.)")));
        return bounded;
    }

    private static void Walk(JsonElement element, int depth, string? label, List<KundaliReportLine> lines)
    {
        if (depth > MaxDepth) return;
        switch (element.ValueKind)
        {
            case JsonValueKind.Object:
                var properties = element.EnumerateObject().Where(property => IsPrintable(property.Value)).ToArray();
                if (properties.Length == 0) return;
                if (label is not null)
                {
                    lines.Add(new KundaliReportLine(depth, label + ":"));
                    depth++;
                }

                foreach (var property in properties)
                    Walk(property.Value, depth, Humanize(property.Name), lines);
                break;

            case JsonValueKind.Array:
                var items = element.EnumerateArray().Where(IsPrintable).ToArray();
                if (items.Length == 0) return;
                if (items.All(IsScalar))
                {
                    lines.Add(new KundaliReportLine(depth,
                        (label is null ? string.Empty : label + ": ") + string.Join(", ", items.Select(Scalar))));
                    return;
                }

                if (label is not null)
                {
                    lines.Add(new KundaliReportLine(depth, label + ":"));
                    depth++;
                }

                foreach (var item in items)
                {
                    if (IsFlatObject(item))
                    {
                        lines.Add(new KundaliReportLine(depth, "- " + string.Join("; ", item.EnumerateObject()
                            .Where(property => IsPrintable(property.Value))
                            .Select(property => property.Value.ValueKind == JsonValueKind.Array
                                ? Humanize(property.Name) + ": " + string.Join(", ", property.Value.EnumerateArray().Select(Scalar))
                                : Humanize(property.Name) + ": " + Scalar(property.Value)))));
                    }
                    else
                    {
                        lines.Add(new KundaliReportLine(depth, "-"));
                        Walk(item, depth + 1, null, lines);
                    }
                }

                break;

            default:
                if (!IsPrintable(element)) return;
                lines.Add(new KundaliReportLine(depth, label is null ? Scalar(element) : label + ": " + Scalar(element)));
                break;
        }
    }

    private static bool IsPrintable(JsonElement element) => element.ValueKind switch
    {
        JsonValueKind.Null or JsonValueKind.Undefined => false,
        JsonValueKind.String => !string.IsNullOrWhiteSpace(element.GetString()),
        JsonValueKind.Array => element.EnumerateArray().Any(IsPrintable),
        JsonValueKind.Object => element.EnumerateObject().Any(property => IsPrintable(property.Value)),
        _ => true
    };

    private static bool IsScalar(JsonElement element) =>
        element.ValueKind is not (JsonValueKind.Object or JsonValueKind.Array);

    /// <summary>An object whose printable members are all scalars or arrays of scalars: printable on one line.</summary>
    private static bool IsFlatObject(JsonElement element) =>
        element.ValueKind == JsonValueKind.Object
        && element.EnumerateObject().Where(property => IsPrintable(property.Value)).All(property =>
            IsScalar(property.Value)
            || (property.Value.ValueKind == JsonValueKind.Array && property.Value.EnumerateArray().All(IsScalar)));

    private static string Scalar(JsonElement element) => element.ValueKind switch
    {
        JsonValueKind.String => element.GetString() ?? string.Empty,
        JsonValueKind.True => "yes",
        JsonValueKind.False => "no",
        JsonValueKind.Number => element.TryGetInt64(out var whole)
            ? whole.ToString(CultureInfo.InvariantCulture)
            : element.GetDouble().ToString("0.####", CultureInfo.InvariantCulture),
        _ => element.GetRawText()
    };

    /// <summary><c>siderealLongitude</c> becomes <c>Sidereal longitude</c>.</summary>
    internal static string Humanize(string name)
    {
        if (string.IsNullOrEmpty(name)) return name;
        var builder = new StringBuilder(name.Length + 8);
        for (var index = 0; index < name.Length; index++)
        {
            var character = name[index];
            if (index > 0 && char.IsUpper(character) && !char.IsUpper(name[index - 1]))
                builder.Append(' ').Append(char.ToLowerInvariant(character));
            else if (index > 0 && char.IsDigit(character) && !char.IsDigit(name[index - 1]))
                builder.Append(' ').Append(character);
            else
                builder.Append(index == 0 ? char.ToUpperInvariant(character) : character);
        }

        return builder.ToString();
    }
}
