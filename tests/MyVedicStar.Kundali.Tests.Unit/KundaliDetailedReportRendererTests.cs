using MyVedicStar.Kundali.Business;
using MyVedicStar.Kundali.Shared;
using Xunit;

namespace MyVedicStar.Kundali.Tests.Unit;

/// <summary>
/// api#57. The detailed-report renderer and the variant dispatcher, asserted at the byte seam rather than on a PDF.
/// </summary>
/// <remarks>
/// <para>
/// The contract says short and detailed differ in <i>how much of a section</i> is rendered, never in <i>which sections</i>
/// are available (KundaliContracts.cs:133). So the properties worth pinning are: the detailed set is exactly the
/// contracted one, it is a strict superset of the short set, and a detailed request can never be served by the short
/// renderer. No assertion here touches bytes, because no byte producer exists - a test that stubbed a PDF would report a
/// green gate that had never rendered anything.
/// </para>
/// </remarks>
public sealed class KundaliDetailedReportRendererTests
{
    private static readonly Guid Account = Guid.Parse("11111111-1111-1111-1111-111111111111");
    private static readonly Guid Profile = Guid.Parse("22222222-2222-2222-2222-222222222222");
    private static readonly DateTimeOffset Now = new(2026, 11, 23, 12, 0, 0, TimeSpan.Zero);

    private static KundaliShortReportPlan Plan(params string[] sections) =>
        KundaliShortReportPlan.ForVariant(KundaliReportVariants.Detailed,
            new KundaliReportRequest(KundaliReportVariants.Detailed, sections), Account, Profile, 41, Now);

    [Fact]
    public void The_detailed_set_is_the_contracted_nine_sections_and_nothing_else()
    {
        var plan = Plan([.. KundaliReportSections.Detailed]);

        Assert.Equal(KundaliReportSections.Detailed, plan.Sections);
        Assert.Equal(KundaliReportVariants.Detailed, plan.Variant);

        // No invented ids: every rendered section must be one the contract publishes for this variant.
        Assert.All(plan.Sections,
            section => Assert.True(KundaliReportSections.IsSupported(KundaliReportVariants.Detailed, section),
                $"'{section}' was rendered by the detailed variant but is not in its contracted set."));
    }

    [Fact]
    public void The_variant_sets_are_allowed_to_differ_in_sections_and_do()
    {
        // api#57 contract inconsistency, resolved as option A: the section SPLIT is intended and the old doc comment
        // ("never in which sections are available") was the error. This pins the intended shape so the prose and the
        // data cannot drift back into contradiction. If someone later collapses Detailed to the short three, this fails
        // and they must say so deliberately rather than discovering it from a comment.
        Assert.Equal(3, KundaliReportSections.Short.Count);
        Assert.Equal(9, KundaliReportSections.Detailed.Count);

        // The six sections only detailed renders - named, because "Detailed has more" is not a checkable statement.
        string[] detailedOnly =
        [
            KundaliSections.Charts, KundaliSections.Yogas, KundaliSections.Ashtakavarga,
            KundaliSections.Bala, KundaliSections.Transits, KundaliSections.Interpretations
        ];

        foreach (var section in detailedOnly)
        {
            Assert.Contains(section, KundaliReportSections.Detailed);
            Assert.DoesNotContain(section, KundaliReportSections.Short);

            // The guarantee the old comment was really about still holds: a section a variant does not render is
            // REFUSED at validation, never silently dropped from a report the caller asked for.
            Assert.True(KundaliReportSections.IsDefined(section));
            Assert.False(KundaliReportSections.IsSupported(KundaliReportVariants.Short, section));
            Assert.True(KundaliReportSections.IsSupported(KundaliReportVariants.Detailed, section));
        }

        // No variant may render a section outside the published catalogue.
        Assert.All(KundaliReportSections.AnyVariant, section => Assert.Contains(section, KundaliSections.All));
    }

    [Fact]
    public void The_detailed_set_contains_every_short_section()
    {
        // The subset relation is the contract's own claim, asserted from the data rather than restated in prose: a
        // detailed report must render everything a short one does, or the two variants would not be a depth difference.
        Assert.All(KundaliReportSections.Short,
            section => Assert.Contains(section, KundaliReportSections.Detailed));

        var plan = Plan([.. KundaliReportSections.Short]);
        Assert.Equal(KundaliReportSections.Short, plan.Sections);
    }

    [Fact]
    public void A_section_outside_the_detailed_set_is_withheld_with_a_reason_not_rendered()
    {
        // The detailed variant renders every section the catalogue publishes, so nothing is withheld - and that is the
        // honest assertion. An earlier draft asserted NotEmpty here, assuming a gap that does not exist; it failed, and
        // the fix is to assert the real property rather than to widen the set until something is left over.
        var plan = Plan([.. KundaliSections.All]);

        Assert.Equal(KundaliReportSections.Detailed, plan.Sections);
        Assert.Empty(plan.WithheldSections);

        // The withholding MACHINERY is still proven, just not by this variant: any published section outside the
        // variant's set must be stated with a reason. Asserted on the short variant, where such sections exist.
        var shortPlan = KundaliShortReportPlan.ForVariant(KundaliReportVariants.Short,
            new KundaliReportRequest(KundaliReportVariants.Short, [.. KundaliSections.All]), Account, Profile, 41, Now);

        Assert.NotEmpty(shortPlan.WithheldSections);
        Assert.All(shortPlan.WithheldSections, failure =>
        {
            Assert.DoesNotContain(failure.Section, shortPlan.Sections);
            Assert.Equal(KundaliReportFailureCodes.SectionUnsupported, failure.Code);
            Assert.False(string.IsNullOrWhiteSpace(failure.Detail));
        });
    }

    [Fact]
    public void The_detailed_withholding_reason_does_not_tell_the_caller_to_request_detailed()
    {
        // The short renderer's advice is "request the detailed report". Carrying that sentence into the detailed
        // variant would instruct a caller to do what they already did - the kind of copy-paste drift that makes an
        // error message actively useless.
        // Nothing is withheld by the detailed variant (it renders the whole catalogue), so the loop would pass
        // vacuously - the "absence reads as a pass" shape. The property is therefore asserted on the SHORT plan, whose
        // withheld entries must also not carry the detailed-variant wording, plus an explicit statement that the
        // detailed plan withholds nothing so the vacuity is visible rather than implied.
        var detailedPlan = Plan([.. KundaliSections.All]);
        Assert.Empty(detailedPlan.WithheldSections);

        var shortPlan = KundaliShortReportPlan.ForVariant(KundaliReportVariants.Short,
            new KundaliReportRequest(KundaliReportVariants.Short, [.. KundaliSections.All]), Account, Profile, 41, Now);

        // Non-vacuous: the short variant does withhold, and its advice is the one that mentions the detailed report.
        Assert.NotEmpty(shortPlan.WithheldSections);
        Assert.All(shortPlan.WithheldSections, failure =>
            Assert.DoesNotContain("this section is outside what any published variant renders",
                failure.Detail ?? string.Empty, StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public async Task With_no_byte_producer_the_detailed_renderer_reports_renderer_unavailable()
    {
        var renderer = new KundaliDetailedReportRenderer(new NoBytes(), TimeProvider.System);

        Assert.False(renderer.IsAvailable);
        var result = await renderer.RenderAsync(Account, Profile,
            new KundaliReportRequest(KundaliReportVariants.Detailed, [.. KundaliReportSections.Detailed]), 41,
            CancellationToken.None);

        Assert.False(result.Succeeded);
        Assert.Null(result.DocumentReference);
        Assert.Equal(KundaliShortReportRenderer.RendererUnavailable, result.FailureCode);
    }

    [Fact]
    public async Task A_detailed_request_with_a_producer_hands_the_seam_the_detailed_plan()
    {
        var producer = new RecordingBytes();
        var renderer = new KundaliDetailedReportRenderer(producer, TimeProvider.System);

        var result = await renderer.RenderAsync(Account, Profile,
            new KundaliReportRequest(KundaliReportVariants.Detailed, [.. KundaliReportSections.Detailed]), 41,
            CancellationToken.None);

        Assert.True(result.Succeeded);
        Assert.NotNull(producer.Seen);
        Assert.Equal(KundaliReportVariants.Detailed, producer.Seen!.Variant);
        Assert.Equal(KundaliReportSections.Detailed, producer.Seen.Sections);
        Assert.Equal(41, producer.Seen.SourceRevision);
        Assert.Equal(Account, producer.Seen.AccountId);
        Assert.Equal(Profile, producer.Seen.ProfileId);
    }

    [Fact]
    public async Task The_dispatcher_routes_each_variant_to_its_own_renderer()
    {
        // The failure this prevents: a host with only the short renderer registered serving a detailed request with a
        // short document that looks complete. Routing by variant makes that unrepresentable.
        var shortProducer = new RecordingBytes();
        var detailedProducer = new RecordingBytes();
        var dispatcher = new KundaliVariantReportRenderer(
            new KundaliShortReportRenderer(shortProducer, TimeProvider.System),
            new KundaliDetailedReportRenderer(detailedProducer, TimeProvider.System));

        await dispatcher.RenderAsync(Account, Profile,
            new KundaliReportRequest(KundaliReportVariants.Short, [.. KundaliReportSections.Short]), 41,
            CancellationToken.None);
        await dispatcher.RenderAsync(Account, Profile,
            new KundaliReportRequest(KundaliReportVariants.Detailed, [.. KundaliReportSections.Detailed]), 41,
            CancellationToken.None);

        Assert.NotNull(shortProducer.Seen);
        Assert.NotNull(detailedProducer.Seen);
        Assert.Equal(KundaliReportVariants.Short, shortProducer.Seen!.Variant);
        Assert.Equal(KundaliReportVariants.Detailed, detailedProducer.Seen!.Variant);
        Assert.Equal(KundaliReportSections.Short, shortProducer.Seen.Sections);
        Assert.Equal(KundaliReportSections.Detailed, detailedProducer.Seen.Sections);
    }

    [Fact]
    public async Task The_dispatcher_refuses_an_unknown_variant_rather_than_defaulting_to_short()
    {
        var shortProducer = new RecordingBytes();
        var detailedProducer = new RecordingBytes();
        var dispatcher = new KundaliVariantReportRenderer(
            new KundaliShortReportRenderer(shortProducer, TimeProvider.System),
            new KundaliDetailedReportRenderer(detailedProducer, TimeProvider.System));

        var result = await dispatcher.RenderAsync(Account, Profile,
            new KundaliReportRequest("poster", [KundaliSections.Overview]), 41, CancellationToken.None);

        Assert.False(result.Succeeded);
        Assert.Equal(KundaliShortReportRenderer.SectionUnsupported, result.FailureCode);

        // Neither renderer may have been reached: silently falling back to short is the defect, not the safe option.
        Assert.Null(shortProducer.Seen);
        Assert.Null(detailedProducer.Seen);
    }

    private sealed class NoBytes : KundaliReportPdfBytes;

    private sealed class RecordingBytes : KundaliReportPdfBytes
    {
        public override bool CanProduceBytes => true;
        public KundaliShortReportPlan? Seen { get; private set; }

        public override Task<string> ProduceAsync(KundaliShortReportPlan plan, CancellationToken token)
        {
            Seen = plan;
            return Task.FromResult("reference-from-producer");
        }
    }
}
