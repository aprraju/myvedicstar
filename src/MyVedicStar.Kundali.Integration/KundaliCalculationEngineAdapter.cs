using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using MyVedicStar.Kundali.Business;
using MyVedicStar.Kundali.Calculation;
using NodaTime;

namespace MyVedicStar.Kundali.Integration;

/// <summary>
/// Adapts the pure calculation engine to the business port. Holds no logic of its own: it maps types and delegates,
/// so a change in the engine cannot be accidentally absorbed here.
/// </summary>
internal sealed class KundaliCalculationEngineAdapter : IKundaliCalculationEngine
{
    private readonly IKundaliEngine _engine;

    public KundaliCalculationEngineAdapter(IKundaliEngine engine) => _engine = engine;

    public KundaliEngineResult Calculate(KundaliEngineInput input)
    {
        ArgumentNullException.ThrowIfNull(input);

        var result = _engine.Calculate(ToRequest(input));

        // Reason codes are passed through rather than re-mapped: the engine's vocabulary is the source of truth, and a
        // translation layer here would silently drift from it.
        return new KundaliEngineResult(result.SiderealSunLongitude, result.SiderealMoonLongitude, result.SunSign,
            result.MoonSign,
            result.VimshottariMahadashas?
                .Select(period => new KundaliEngineDasha(period.Lord, period.StartUtc, period.EndUtc,
                    period.IsRemainder))
                .ToArray(),
            result.YoginiPeriods?
                .Select(period => new KundaliEngineYoginiPeriod(period.Name, period.Ruler, period.StartUtc,
                    period.EndUtc, period.IsRemainder))
                .ToArray(),
            result.CharaSignPeriods?
                .Select(period => new KundaliEngineCharaPeriod(period.Sign, period.StartUtc, period.EndUtc,
                    period.Years))
                .ToArray(),
            result.Gaps.Select(gap => new KundaliEngineGap(gap.Path, gap.Reason)).ToArray(),
            result.GrahaPositions?.Grahas
                .Select(ToPort)
                .ToArray(),
            result.SiderealAscendantLongitude);
    }

    public KundaliEngineDashaTimeline CalculateDashaTimeline(KundaliDashaQuery query)
    {
        ArgumentNullException.ThrowIfNull(query);

        var result = _engine.Calculate(ToRequest(query.Input));
        var at = query.At ?? throw new ArgumentNullException(nameof(query),
            "The caller must supply the query instant; the adapter never reads a clock.");
        var instant = Instant.FromDateTimeOffset(at);
        var gaps = result.Gaps.Select(gap => new KundaliEngineGap(gap.Path, gap.Reason)).ToArray();
        var grahas = result.GrahaPositions?.Grahas.Select(ToPort).ToArray();

        var vimshottari = VimshottariRoots(result);
        var yogini = YoginiRoots(result);
        var chara = CharaRoots(result);
        var children = query.ExpandPath is { } expand
            ? Expand(query.ExpandSystem, expand, vimshottari, yogini, chara)
            : null;

        var mahadashas = result.VimshottariMahadashas?
            .Select(period => new KundaliEngineDasha(period.Lord, period.StartUtc, period.EndUtc, period.IsRemainder))
            .ToArray() ?? [];

        return new KundaliEngineDashaTimeline(result.SiderealMoonLongitude, mahadashas,
            vimshottari is null
                ? []
                : Levels(DashaDrillDown.PathAt(vimshottari, instant, DashaDrillDown.VimshottariChildren,
                    DashaDrillDown.VimshottariLevels), VimshottariLevelNames),
            Yogini(result), Chara(result), gaps, grahas,
            chara is null
                ? []
                : Levels(DashaDrillDown.PathAt(chara, instant, DashaDrillDown.CharaChildren, DashaDrillDown.TwoLevels),
                    LevelNames),
            yogini is null
                ? []
                : Levels(DashaDrillDown.PathAt(yogini, instant, DashaDrillDown.YoginiChildren,
                    DashaDrillDown.TwoLevels), YoginiLevelNames),
            children);
    }

    /// <summary>Children of the period the path names, for the requested system; null when that system's timeline
    /// is withheld for this chart (the engine's gap says why).</summary>
    private static KundaliEngineDashaChildren? Expand(string? system, IReadOnlyList<int> path,
        IReadOnlyList<DashaNode>? vimshottari, IReadOnlyList<DashaNode>? yogini, IReadOnlyList<DashaNode>? chara)
    {
        var (roots, children, levels, names) = system switch
        {
            "yogini" => (yogini, (Func<DashaNode, IReadOnlyList<DashaNode>>)DashaDrillDown.YoginiChildren,
                DashaDrillDown.TwoLevels, YoginiLevelNames),
            "chara" => (chara, DashaDrillDown.CharaChildren, DashaDrillDown.TwoLevels, LevelNames),
            _ => (vimshottari, DashaDrillDown.VimshottariChildren, DashaDrillDown.VimshottariLevels,
                VimshottariLevelNames),
        };
        if (roots is null)
            return null;

        var resolved = DashaDrillDown.Resolve(roots, path, children, levels);
        if (resolved is not { } found)
            return new KundaliEngineDashaChildren(false, [], []);

        return new KundaliEngineDashaChildren(true, Levels(found.Chain, names),
            found.Children.Select(node => Level(node, names[path.Count])).ToArray());
    }

    private static IReadOnlyList<DashaNode>? VimshottariRoots(KundaliCalculationResult result) =>
        result.VimshottariMahadashas is { Count: > 0 } periods
            ? DashaDrillDown.VimshottariRoots(periods.Select(period => new VimshottariPeriod(period.Lord,
                Instant.FromDateTimeOffset(period.StartUtc), Instant.FromDateTimeOffset(period.EndUtc),
                period.IsRemainder)).ToArray())
            : null;

    private static IReadOnlyList<DashaNode>? YoginiRoots(KundaliCalculationResult result) =>
        result.YoginiPeriods is { Count: > 0 } periods
            ? DashaDrillDown.YoginiRoots(periods.Select(period => new YoginiPeriod(period.Name, period.Ruler,
                Instant.FromDateTimeOffset(period.StartUtc), Instant.FromDateTimeOffset(period.EndUtc),
                period.IsRemainder)).ToArray())
            : null;

    private static IReadOnlyList<DashaNode>? CharaRoots(KundaliCalculationResult result) =>
        result.CharaSignPeriods is { Count: > 0 } periods
            ? DashaDrillDown.CharaRoots(periods.Select(period => new CharaPeriod(period.Sign,
                Instant.FromDateTimeOffset(period.StartUtc), Instant.FromDateTimeOffset(period.EndUtc),
                period.Years)).ToArray())
            : null;

    private static KundaliEngineDashaLevel[] Levels(IReadOnlyList<DashaNode> nodes, string[] names) =>
        nodes.Select((node, index) => Level(node, names[index])).ToArray();

    private static KundaliEngineDashaLevel Level(DashaNode node, string name) =>
        new(node.Lord, name, node.Start.ToDateTimeOffset(), node.End.ToDateTimeOffset());

    /// <summary>
    /// Natal-only adapter: transits are answered by <see cref="KundaliTransitAdapter"/>, which wraps this type. Refused
    /// rather than returning an empty sky, because an empty result here would look like a profile with no transits.
    /// </summary>
    public KundaliEngineTransits CalculateTransits(KundaliTransitQuery query) =>
        throw new NotSupportedException(
            "The natal calculation adapter does not serve transits; resolve IKundaliCalculationEngine instead.");

    public KundaliEngineAnnualChart CalculateAnnualChart(KundaliAnnualChartQuery query)
    {
        ArgumentNullException.ThrowIfNull(query);

        var result = _engine.CalculateAnnualChart(ToRequest(query.Input), query.Year, query.KnownReturnUtc);
        return new KundaliEngineAnnualChart(result.Year, result.CompletedYears, result.ReturnInstantUtc,
            result.NatalSunSiderealLongitude, result.AyanamsaDegrees,
            result.Grahas?.Grahas
                .Select(ToPort)
                .ToArray(),
            result.Gaps.Select(gap => new KundaliEngineGap(gap.Path, gap.Reason)).ToArray(),
            result.AnnualAscendantSiderealLongitude, result.MunthaSign,
            result.YearLord is { } lord ? new KundaliEngineYearLord(lord.Graha, lord.Rule, lord.VishwaBala) : null);
    }

    /// <summary>The Yogini periods for the dasha section. They were once dropped here, so the Yogini system always
    /// answered "engine-unavailable" even when the engine had built the sequence.</summary>
    private static KundaliEngineYoginiPeriod[]? Yogini(KundaliCalculationResult result) =>
        result.YoginiPeriods?
            .Select(period => new KundaliEngineYoginiPeriod(period.Name, period.Ruler, period.StartUtc,
                period.EndUtc, period.IsRemainder))
            .ToArray();

    /// <summary>The Chara mahadashas for the dasha section; null when the engine withheld them (its gap says why).</summary>
    private static KundaliEngineCharaPeriod[]? Chara(KundaliCalculationResult result) =>
        result.CharaSignPeriods?
            .Select(period => new KundaliEngineCharaPeriod(period.Sign, period.StartUtc, period.EndUtc, period.Years))
            .ToArray();


    /// <summary>One mapping from the engine's graha row to the port's, shared by every path so the natal, dasha and
    /// annual sections cannot disagree about which fields travel (the retrograde flag was once dropped here).</summary>
    private static KundaliEngineGrahaPosition ToPort(KundaliGrahaPosition graha) =>
        new(graha.Graha, graha.SiderealLongitude, graha.Sign, graha.Reason, graha.Retrograde);

    /// <summary>Path position to level name. Indexed because the engine returns the chain outermost first.</summary>
    private static readonly string[] LevelNames = ["Mahadasha", "Antara"];

    /// <summary>Vimshottari's four levels, outermost first.</summary>
    private static readonly string[] VimshottariLevelNames = ["Mahadasha", "Antara", "Pratyantar", "Sookshma"];

    /// <summary>Yogini's two levels: the dasha keeps the engine's existing "Yogini" level name.</summary>
    private static readonly string[] YoginiLevelNames = ["Yogini", "Antara"];

    /// <summary>Single mapping from the port type to the engine request. Kept in one place so a new request
    /// field cannot be threaded through one path and forgotten in another.</summary>
    private static KundaliCalculationRequest ToRequest(KundaliEngineInput input) => new(input.BirthDate,
        input.BirthTimeMode, input.BirthTime, input.Latitude, input.Longitude, input.TimezoneId, input.Ayanamsa);
}


public static class KundaliCalculationEngineRegistration
{
    /// <summary>
    /// Replaces the business-layer fallback with the real engine. The engine is constructed from the host's
    /// IEphemeris and IAyanamsa, so this project never creates a provider of its own.
    /// </summary>
    public static IServiceCollection AddKundaliCalculationEngine(this IServiceCollection services)
    {
        // The graha surface is wired from the same container, so the selected provider decides both the Sun/Moon port
        // and the nine grahas. The reference set is read from the deployed astronomy assets rather than compiled in,
        // so adding a published reference is a data change with a visible diff, never a code edit.
        services.AddScoped<Calculation.IKundaliEngine>(provider => new Calculation.KundaliEngine(
            provider.GetRequiredService<MyVedicStar.Astronomy.Calculation.IEphemeris>(),
            provider.GetRequiredService<MyVedicStar.Astronomy.Calculation.IAyanamsa>())
        {
            GrahaProvider = provider.GetService<MyVedicStar.Astronomy.Calculation.IGrahaPositionsProvider>(),
            PlanetaryReferences = GrahaReferences.Load(provider),
            AscendantReferences = AscendantReferenceSet.Load(),
        });
        // KUN-13: one registration for the port. The adapter delegates natal work to the real engine and adds the
        // transit surface, so there is still exactly one IKundaliCalculationEngine in the container - a second
        // registration would make the resolved implementation depend on registration order.
        services.Replace(ServiceDescriptor.Scoped<IKundaliCalculationEngine>(provider => new KundaliTransitAdapter(
            BuildTransitCalculator(provider),
            new KundaliCalculationEngineAdapter(provider.GetRequiredService<Calculation.IKundaliEngine>()))));
        services.AddKundaliDivisionalMapper();
        services.AddKundaliDignityRules();
        return services;
    }

    /// <summary>
    /// The transit calculator, built from the same graha port and ayanamsa the natal engine uses, so a transit date and
    /// a natal position can never disagree about where a graha was.
    /// </summary>
    private static TransitCalculator BuildTransitCalculator(IServiceProvider provider) => new(
        RequireGrahaProvider(provider),
        provider.GetRequiredService<MyVedicStar.Astronomy.Calculation.IAyanamsa>());

    /// <summary>
    /// The graha port is required for transits rather than optional: a transit section that silently received no graha
    /// source would report an empty sky, which is indistinguishable from a profile with no transits. Failing at
    /// composition makes the missing registration a startup error instead of a wrong answer.
    /// </summary>
    private static MyVedicStar.Astronomy.Calculation.IGrahaPositionsProvider RequireGrahaProvider(IServiceProvider provider) =>
        provider.GetService<MyVedicStar.Astronomy.Calculation.IGrahaPositionsProvider>()
        ?? throw new InvalidOperationException(
            "Transits need the graha positions port, but none is registered. Register the provider with " +
            "AddAstronomyProvider before AddKundaliCalculationEngine.");
}