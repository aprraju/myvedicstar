using MyVedicStar.Kundali.Shared;

namespace MyVedicStar.Kundali.Business;

/// <summary>
/// KUN-17 (api#57) short-report renderer. Selects the sections a short report claims, records which requested sections
/// it is withholding and why, and hands the document body to a <b>named byte seam</b> that refuses.
/// </summary>
/// <remarks>
/// <para><b>Why this class has no PDF library.</b> A document format nobody has specified, behind a licence review and a
/// supply-chain entry, is a decision rather than an implementation detail, and PR #198 deliberately left the port
/// implementation-free for that reason. Adding a package here would also make the two byte-level properties
/// (section set, withheld sections stated) <i>look</i> proven while nothing had been rendered.</para>
/// <para><b>What is proven here, and what is not.</b> This class proves what reaches the byte seam: the short section
/// set, in contract order, and a withheld-section statement for every requested section it does not render. It does
/// <b>not</b> prove anything about bytes, because it produces none. <see cref="KundaliReportPdfBytes"/> is the single
/// place a future byte producer plugs in, and until one exists it refuses by name.</para>
/// <para><b>Refusing rather than stubbing.</b> The seam throws instead of returning a placeholder document. A
/// placeholder would satisfy every downstream assertion and turn "no renderer" into "a document that looks real", which
/// is the same defect as a fabricated reference value.</para>
/// </remarks>
public sealed class KundaliShortReportRenderer : IKundaliReportRenderer
{
    /// <summary>This host has no byte producer, so no document can be produced here.</summary>
    public const string RendererUnavailable = "renderer-unavailable";

    /// <summary>No section this variant renders was requested, so the document would be empty.</summary>
    public const string SectionUnsupported = "section-unsupported";

    private readonly KundaliReportPdfBytes _bytes;
    private readonly TimeProvider _clock;

    public KundaliShortReportRenderer(KundaliReportPdfBytes bytes, TimeProvider clock)
    {
        ArgumentNullException.ThrowIfNull(bytes);
        ArgumentNullException.ThrowIfNull(clock);
        _bytes = bytes;
        _clock = clock;
    }

    /// <summary>
    /// Armed for the bytes leg only. Availability is not a capability probe: it is this host saying whether a byte
    /// producer exists, so the facade settles `renderer-unavailable` instead of a report that never arrives.
    /// </summary>
    public bool IsAvailable => _bytes.CanProduceBytes;

    /// <inheritdoc />
    public bool IsCurrent(string documentReference) => _bytes.IsCurrent(documentReference);

    /// <inheritdoc />
    public async Task<KundaliReportRenderResult> RenderAsync(Guid accountId, Guid profileId,
        KundaliReportRequest request, long sourceRevision, CancellationToken token,
        KundaliReportRenderContext? context = null)
    {
        ArgumentNullException.ThrowIfNull(request);

        if (!IsAvailable)
        {
            return new KundaliReportRenderResult(Succeeded: false, DocumentReference: null,
                EmptySections: [], FailureCode: RendererUnavailable);
        }

        // The plan is computed and handed over as a value, so the section selection and the withheld statement are
        // asserted at the seam this class owns rather than inferred from a document nobody can read.
        var plan = KundaliShortReportPlan.ForVariant(KundaliReportVariants.Short, request, accountId, profileId,
            sourceRevision, _clock.GetUtcNow(), context);

        if (plan.Sections.Count == 0)
        {
            return new KundaliReportRenderResult(Succeeded: false, DocumentReference: null,
                EmptySections: [], FailureCode: SectionUnsupported);
        }

        // NAME: this is the line where a byte producer plugs in. Replace nothing above it and nothing below it: the
        // plan is already the complete description of the document, so a renderer for a future variant bolts on here.
        var documentReference = await _bytes.ProduceAsync(plan, token).ConfigureAwait(false);

        return new KundaliReportRenderResult(Succeeded: true, DocumentReference: documentReference,
            EmptySections: plan.EmptySections, FailureCode: null);
    }
}

/// <summary>
/// The complete description of a short report document: what it renders, what it withholds, and why.
/// </summary>
/// <remarks>
/// <para><b>A withheld section is stated, not omitted.</b> The short variant renders three of the nine published
/// sections. A reader holding that document must be able to tell a short report from an incomplete one, so every
/// section the caller <i>could</i> have asked for and this variant does not render is listed with a reason. Silence
/// would be indistinguishable from a bug.</para>
/// <para><b>Requested-but-unsupported is a different answer from withheld-by-variant.</b> A section the caller actually
/// requested and this variant cannot render is <c>section-unsupported</c>; a section that exists in the catalogue but was
/// never requested is simply absent from the document and does not need a failure code. Collapsing those two would
/// report a problem with the request that does not exist.</para>
/// </remarks>
/// <param name="AccountId">Owner, carried so the byte producer cannot render another account's profile by mistake.</param>
/// <param name="ProfileId">The profile the document describes.</param>
/// <param name="SourceRevision">The profile revision the document is bound to.</param>
/// <param name="Variant">The variant id, recorded rather than inferred from the section set.</param>
/// <param name="Sections">Sections rendered, in contract order.</param>
/// <param name="WithheldSections">Sections the catalogue publishes that this variant does not render, with reasons.</param>
/// <param name="EmptySections">Sections that were selected but produced no content.</param>
/// <param name="RequestedAtUtc">When the request was made, from the injected clock.</param>
public sealed record KundaliShortReportPlan(
    Guid AccountId,
    Guid ProfileId,
    long SourceRevision,
    string Variant,
    IReadOnlyList<string> Sections,
    IReadOnlyList<KundaliReportFailure> WithheldSections,
    IReadOnlyList<string> EmptySections,
    DateTimeOffset RequestedAtUtc)
{
    /// <summary>
    /// The report being produced and the content of its sections, or null when the caller supplied none (a direct
    /// renderer call). With no context nothing is reported empty, because nothing was read.
    /// </summary>
    public KundaliReportRenderContext? Context { get; init; }

    /// <summary>
    /// The short report over <paramref name="request"/>. Pure: no clock read, no store, no client.
    /// </summary>
    /// <remarks>
    /// The section set comes from <see cref="KundaliReportSections.Short"/> and is intersected with what was requested -
    /// never from the request directly. A renderer that rendered whatever it was handed would make the variant a label
    /// rather than a selection rule.
    /// </remarks>
    public static KundaliShortReportPlan For(KundaliReportRequest request, Guid accountId, Guid profileId,
        long sourceRevision, DateTimeOffset requestedAtUtc) =>
        ForVariant(KundaliReportVariants.Short, request, accountId, profileId, sourceRevision, requestedAtUtc);

    /// <summary>
    /// The plan for any variant, over that variant's own contracted section set.
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>Why this is one implementation and not two.</b> The contract says short and detailed differ in <i>how much of a
    /// section</i> is rendered, never in <i>which sections exist</i> (KundaliContracts.cs:133). The section SET differs by
    /// variant and is already data (<see cref="KundaliReportSections.For"/>); the selection rule - intersect with the
    /// request, in contract order, and state every unrendered published section with a reason - is identical. Writing
    /// it twice is how the two variants would drift into disagreeing about withholding.
    /// </para>
    /// <para>
    /// <b>The withheld reason is variant-specific and derived, not fixed.</b> A short report's withholding is advice to
    /// ask for the detailed one; a detailed report's withholding is a limitation of the detailed variant itself, and
    /// telling that caller to "request the detailed report" would be an instruction they have already followed.
    /// </para>
    /// </remarks>
    public static KundaliShortReportPlan ForVariant(string variant, KundaliReportRequest request, Guid accountId,
        Guid profileId, long sourceRevision, DateTimeOffset requestedAtUtc,
        KundaliReportRenderContext? context = null)
    {
        ArgumentNullException.ThrowIfNull(request);

        var variantSet = KundaliReportSections.For(variant);

        // An unknown variant has no contracted set, so it can select nothing. Returning a plan with no sections lets the
        // renderer report `section-unsupported` rather than this factory inventing a renderable default for a variant the
        // contract does not define.
        // Intersection in CONTRACT order, so two identical requests produce identical plans regardless of request order.
        var rendered = variantSet
            .Where(section => request.Sections.Contains(section, StringComparer.Ordinal))
            .ToArray();

        // Every published section this variant does not render, stated with a reason rather than left to be inferred.
        var withheld = KundaliSections.All
            .Where(section => !variantSet.Contains(section, StringComparer.Ordinal))
            .Select(section => new KundaliReportFailure(section,
                KundaliReportFailureCodes.SectionUnsupported,
                variant == KundaliReportVariants.Short
                    ? "Not rendered by the short variant; request the detailed report for this section."
                    : $"Not rendered by the {variant} variant; this section is outside what any published variant renders."))
            .ToArray();

        return new KundaliShortReportPlan(accountId, profileId, sourceRevision,
            Variant: variant,
            Sections: rendered,
            WithheldSections: withheld,
            // A selected section the facade could not read, or that read as nothing, is named here so the report says
            // so (section-empty) and the document prints an explicit "no content" sentence for it.
            EmptySections: context is null
                ? []
                : rendered.Where(section => !context.HasContent(section)).ToArray(),
            RequestedAtUtc: requestedAtUtc)
        {
            Context = context
        };
    }
}
