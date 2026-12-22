namespace MyVedicStar.Kundali.Shared;

/// <summary>KUN-17 media types a report document can be served as. One today: the deterministic PDF.</summary>
public static class KundaliReportDocumentFormats
{
    /// <summary>The MIME type of every stored report document.</summary>
    public const string PdfContentType = "application/pdf";
}

/// <summary>
/// A stored report document opened for reading. The caller owns <see cref="Content"/> and must dispose it.
/// </summary>
/// <param name="Content">The document bytes, streamed rather than buffered.</param>
/// <param name="ContentType">The stored MIME type.</param>
/// <param name="Length">The byte length when the store knows it, so the response can carry Content-Length.</param>
public sealed record KundaliReportDocument(Stream Content, string ContentType, long? Length);

/// <summary>
/// The outcome of a report download (KUN-17). Either the document, or the fact that the link has expired.
/// </summary>
/// <remarks>
/// <para>Expiry is a value rather than an exception because it is not an error in the request: the link was valid when
/// issued and its lease has run out, which the API reports as 410 Gone so the caller knows to read the report again for
/// a fresh link. A missing or foreign report is still raised as not-found by the facade, so the two are never confused.</para>
/// </remarks>
public sealed record KundaliReportDownload
{
    private KundaliReportDownload(KundaliReportDocument? document, string? fileName, DateTimeOffset? expiredAtUtc)
    {
        Document = document;
        FileName = fileName;
        ExpiredAtUtc = expiredAtUtc;
    }

    /// <summary>The opened document, or null when the link expired.</summary>
    public KundaliReportDocument? Document { get; }

    /// <summary>The attachment file name. Built from the variant and revision only: no profile name, no ids.</summary>
    public string? FileName { get; }

    /// <summary>When the lease ran out, or null when the document is being served.</summary>
    public DateTimeOffset? ExpiredAtUtc { get; }

    /// <summary>True when the lease has run out and no document is served.</summary>
    public bool IsExpired => Document is null;

    /// <summary>A served document.</summary>
    public static KundaliReportDownload Ready(KundaliReportDocument document, string fileName) =>
        new(document ?? throw new ArgumentNullException(nameof(document)),
            string.IsNullOrWhiteSpace(fileName) ? throw new ArgumentException("A file name is required.", nameof(fileName)) : fileName,
            null);

    /// <summary>A lease that has run out at <paramref name="expiredAtUtc"/>.</summary>
    public static KundaliReportDownload Expired(DateTimeOffset expiredAtUtc) => new(null, null, expiredAtUtc);
}
