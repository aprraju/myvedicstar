using MyVedicStar.Kundali.Shared;

namespace MyVedicStar.Kundali.Business;

/// <summary>
/// KUN-17 (api#57) detailed-report renderer. Same port, same byte seam, wider section set.
/// </summary>
/// <remarks>
/// <para><b>What "detailed" means, per the contract.</b> <see cref="KundaliReportVariants"/> states that short and detailed
/// differ in <i>how much of a section</i> is rendered, never in <i>which sections are available</i>. The section set is
/// therefore not invented here: it is <see cref="KundaliReportSections.Detailed"/> read through
/// <see cref="KundaliShortReportPlan.ForVariant"/>, which is the same selection rule the short renderer uses. This class
/// contributes no new section ids and no new selection logic - only the variant it renders.</para>
/// <para><b>Why it is not a subclass of the short renderer.</b> The two share the port and the plan factory, and
/// inheritance would suggest a relationship the contract does not have: a detailed report is not a short report with
/// extras bolted on at one level, it is the same pipeline over a different contracted set. Composition is the honest
/// shape, and it keeps <see cref="KundaliShortReportRendererTests"/> measuring the short variant alone.</para>
/// <para><b>The byte seam is unchanged.</b> Detailed reports reach <see cref="KundaliReportPdfBytes"/> exactly as short
/// ones do, so the "no PDF library" decision, the licence review and the single place a byte producer plugs in are all
/// still true. Nothing here produces bytes.</para>
/// </remarks>
public sealed class KundaliDetailedReportRenderer : IKundaliReportRenderer
{
    private readonly KundaliReportPdfBytes _bytes;
    private readonly TimeProvider _clock;

    public KundaliDetailedReportRenderer(KundaliReportPdfBytes bytes, TimeProvider clock)
    {
        ArgumentNullException.ThrowIfNull(bytes);
        ArgumentNullException.ThrowIfNull(clock);
        _bytes = bytes;
        _clock = clock;
    }

    /// <inheritdoc cref="KundaliShortReportRenderer.IsAvailable" />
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
                EmptySections: [], FailureCode: KundaliShortReportRenderer.RendererUnavailable);
        }

        var plan = KundaliShortReportPlan.ForVariant(KundaliReportVariants.Detailed, request, accountId, profileId,
            sourceRevision, _clock.GetUtcNow(), context);

        if (plan.Sections.Count == 0)
        {
            return new KundaliReportRenderResult(Succeeded: false, DocumentReference: null,
                EmptySections: [], FailureCode: KundaliShortReportRenderer.SectionUnsupported);
        }

        var documentReference = await _bytes.ProduceAsync(plan, token).ConfigureAwait(false);

        return new KundaliReportRenderResult(Succeeded: true, DocumentReference: documentReference,
            EmptySections: plan.EmptySections, FailureCode: null);
    }
}

/// <summary>
/// Routes a request to the renderer that owns its variant.
/// </summary>
/// <remarks>
/// <para><b>Why a dispatcher rather than two registrations.</b> <see cref="IKundaliReportRenderer"/> is resolved once and
/// asked to render whatever variant the request carries, so a host cannot be composed into a state where the detailed
/// renderer is missing and detailed requests silently fall through to the short one. That fall-through is the specific
/// failure this exists to prevent: a caller asking for detailed would receive a short document that looks complete.</para>
/// <para><b>An unknown variant is refused, not defaulted.</b> The request validator rejects unknown variants before this
/// point, so reaching here with one means the contract and the validator disagree - a bug, reported as
/// <c>section-unsupported</c> rather than rendering something defensible-looking.</para>
/// </remarks>
public sealed class KundaliVariantReportRenderer(KundaliShortReportRenderer shortRenderer,
    KundaliDetailedReportRenderer detailedRenderer) : IKundaliReportRenderer
{
    private readonly KundaliShortReportRenderer _short = shortRenderer
        ?? throw new ArgumentNullException(nameof(shortRenderer));
    private readonly KundaliDetailedReportRenderer _detailed = detailedRenderer
        ?? throw new ArgumentNullException(nameof(detailedRenderer));

    /// <summary>True when either variant can produce bytes. Neither can on a host with no byte producer.</summary>
    public bool IsAvailable => _short.IsAvailable || _detailed.IsAvailable;

    /// <inheritdoc />
    public bool IsCurrent(string documentReference) =>
        _short.IsCurrent(documentReference) && _detailed.IsCurrent(documentReference);

    /// <inheritdoc />
    public Task<KundaliReportRenderResult> RenderAsync(Guid accountId, Guid profileId, KundaliReportRequest request,
        long sourceRevision, CancellationToken token, KundaliReportRenderContext? context = null)
    {
        ArgumentNullException.ThrowIfNull(request);

        return request.Variant switch
        {
            KundaliReportVariants.Short => _short.RenderAsync(accountId, profileId, request, sourceRevision, token, context),
            KundaliReportVariants.Detailed => _detailed.RenderAsync(accountId, profileId, request, sourceRevision,
                token, context),
            _ => Task.FromResult(new KundaliReportRenderResult(Succeeded: false, DocumentReference: null,
                EmptySections: [], FailureCode: KundaliShortReportRenderer.SectionUnsupported))
        };
    }
}
