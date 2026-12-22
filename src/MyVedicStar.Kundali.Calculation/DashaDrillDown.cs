using NodaTime;

namespace MyVedicStar.Kundali.Calculation;

/// <summary>
/// One dasha period at any level, with the theoretical start of its full term.
/// </summary>
/// <param name="Lord">The lord (Vimshottari planet, Yogini name or Chara sign).</param>
/// <param name="FullStart">Where the period's full term would begin. Earlier than <paramref name="Start"/> only for a
/// period already running at birth (the balance of the first mahadasha, and the sub-periods inside it).</param>
/// <param name="Start">Where the period begins in this life: birth, for a period running at birth.</param>
/// <param name="End">Exclusive end.</param>
public sealed record DashaNode(string Lord, Instant FullStart, Instant Start, Instant End);

/// <summary>
/// Drill-down through the levels of a dasha: Vimshottari to four levels (Mahadasha, Antardasha, Pratyantardasha,
/// Sookshma), Yogini and Chara to two.
/// </summary>
/// <remarks>
/// <para><b>Vimshottari</b> (BPHS ch. 46-47, Santhanam): every level divides its parent in the proportion of the
/// sub-lord's years to 120, starting with the parent's own lord and following the nine-lord order. The same rule is
/// applied at each level.</para>
/// <para><b>The period running at birth.</b> The balance of the first mahadasha is the tail of a full term, so its
/// antardashas are those of the FULL term with the ones already elapsed at birth dropped and the one running at birth
/// cut at birth - not the full set squeezed into the balance. <see cref="DashaNode.FullStart"/> carries the full
/// term's start for exactly this reason, and the same clipping applies at every deeper level.</para>
/// <para><b>Yogini</b>: antardashas begin with the mahadasha's own yogini and follow the cycle order, each lasting the
/// mahadasha's length times its own years over the 36-year cycle (the Vimshottari method applied to Yogini, as
/// documented for Maitreya: "Antardasas must be calculated similar to the Antardasas of Vimsottari Dasa").</para>
/// <para><b>Chara</b>: K. N. Rao's twelve equal antardashas (<see cref="CharaDasha.BuildAntardashas"/>).</para>
/// </remarks>
public static class DashaDrillDown
{
    /// <summary>Deepest Vimshottari level this module builds (1 = mahadasha ... 4 = sookshma).</summary>
    public const int VimshottariLevels = 4;

    /// <summary>Levels for Yogini and Chara: dasha and antardasha.</summary>
    public const int TwoLevels = 2;

    /// <summary>Vimshottari mahadashas as nodes; the remainder's full term is reconstructed from its lord's years.</summary>
    public static IReadOnlyList<DashaNode> VimshottariRoots(IReadOnlyList<VimshottariPeriod> mahadashas)
    {
        ArgumentNullException.ThrowIfNull(mahadashas);
        return mahadashas
            .Select(period => new DashaNode(period.Lord,
                period.IsRemainder
                    ? period.EndUtc - YearsDuration(VimshottariDasha.YearsOf(period.Lord))
                    : period.StartUtc,
                period.StartUtc, period.EndUtc))
            .ToArray();
    }

    /// <summary>Yogini dashas as nodes; the remainder's full term is reconstructed from its years.</summary>
    public static IReadOnlyList<DashaNode> YoginiRoots(IReadOnlyList<YoginiPeriod> periods)
    {
        ArgumentNullException.ThrowIfNull(periods);
        return periods
            .Select(period => new DashaNode(period.Name,
                period.IsRemainder ? period.EndUtc - YearsDuration(YoginiDasha.YearsOf(period.Name)) : period.StartUtc,
                period.StartUtc, period.EndUtc))
            .ToArray();
    }

    /// <summary>Chara mahadashas as nodes. Chara has no balance at birth: the first period starts at birth.</summary>
    public static IReadOnlyList<DashaNode> CharaRoots(IReadOnlyList<CharaPeriod> periods)
    {
        ArgumentNullException.ThrowIfNull(periods);
        return periods.Select(period => new DashaNode(period.Sign, period.StartUtc, period.StartUtc, period.EndUtc))
            .ToArray();
    }

    /// <summary>The Vimshottari sub-periods of one period, clipped to the part of it inside this life.</summary>
    public static IReadOnlyList<DashaNode> VimshottariChildren(DashaNode parent) =>
        Proportional(parent, VimshottariDasha.Lords, VimshottariDasha.YearsOf, VimshottariDasha.CycleYears);

    /// <summary>The Yogini antardashas of one Yogini dasha, clipped to the part inside this life.</summary>
    public static IReadOnlyList<DashaNode> YoginiChildren(DashaNode parent) =>
        Proportional(parent, YoginiDasha.Names, YoginiDasha.YearsOf, YoginiDasha.CycleYears);

    /// <summary>The twelve Chara antardashas of one Chara mahadasha.</summary>
    public static IReadOnlyList<DashaNode> CharaChildren(DashaNode parent)
    {
        ArgumentNullException.ThrowIfNull(parent);
        return CharaDasha.BuildAntardashas(new CharaPeriod(parent.Lord, parent.Start, parent.End))
            .Select(period => new DashaNode(period.Sign, period.StartUtc, period.StartUtc, period.EndUtc))
            .ToArray();
    }

    /// <summary>
    /// Follows <paramref name="path"/> (zero-based indices, one per level) from the roots and returns the chain of
    /// selected periods and the children of the last one. Null when an index is out of range or the path is deeper
    /// than <paramref name="levels"/> - 1 allows.
    /// </summary>
    public static (IReadOnlyList<DashaNode> Chain, IReadOnlyList<DashaNode> Children)? Resolve(
        IReadOnlyList<DashaNode> roots, IReadOnlyList<int> path, Func<DashaNode, IReadOnlyList<DashaNode>> children,
        int levels)
    {
        ArgumentNullException.ThrowIfNull(roots);
        ArgumentNullException.ThrowIfNull(path);
        ArgumentNullException.ThrowIfNull(children);
        if (path.Count >= levels)
            return null;

        var chain = new List<DashaNode>(path.Count);
        var current = roots;
        foreach (var index in path)
        {
            if (index < 0 || index >= current.Count)
                return null;
            var node = current[index];
            chain.Add(node);
            current = children(node);
        }

        return (chain, current);
    }

    /// <summary>
    /// The chain of periods containing <paramref name="at"/>, outermost first, down to <paramref name="levels"/>
    /// levels. Empty (never partial) when the instant lies outside the roots.
    /// </summary>
    public static IReadOnlyList<DashaNode> PathAt(IReadOnlyList<DashaNode> roots, Instant at,
        Func<DashaNode, IReadOnlyList<DashaNode>> children, int levels)
    {
        ArgumentNullException.ThrowIfNull(roots);
        ArgumentNullException.ThrowIfNull(children);

        var chain = new List<DashaNode>(levels);
        var current = roots;
        for (var level = 0; level < levels; level++)
        {
            // Floating-point edge: an instant at the very end of a parent can miss every child by a tick; the last child
            // ends exactly at the parent's end, so it is the one the instant belongs to.
            var node = current.FirstOrDefault(period => at >= period.Start && at < period.End)
                       ?? (level == 0 ? null : current.LastOrDefault());
            if (node is null)
                return [];
            chain.Add(node);
            current = children(node);
        }

        return chain;
    }

    private static IReadOnlyList<DashaNode> Proportional(DashaNode parent, IReadOnlyList<string> order,
        Func<string, double> yearsOf, double cycleYears)
    {
        ArgumentNullException.ThrowIfNull(parent);
        if (parent.End <= parent.Start)
            return [];

        var startIndex = order.ToList().IndexOf(parent.Lord);
        if (startIndex < 0)
            throw new ArgumentException($"'{parent.Lord}' is not a lord of this dasha.", nameof(parent));

        var fullDays = (parent.End - parent.FullStart).TotalDays;
        var result = new List<DashaNode>(order.Count);
        var cursorDays = 0.0;
        for (var step = 0; step < order.Count; step++)
        {
            var lord = order[(startIndex + step) % order.Count];
            var last = step == order.Count - 1;
            var subDays = last ? fullDays - cursorDays : fullDays * (yearsOf(lord) / cycleYears);
            var fullStart = cursorDays == 0.0 ? parent.FullStart : parent.FullStart + Duration.FromDays(cursorDays);
            var end = last ? parent.End : parent.FullStart + Duration.FromDays(cursorDays + subDays);
            cursorDays += subDays;

            // Elapsed before this life: dropped. Running at birth: cut at birth, its full start kept for the level below.
            if (end <= parent.Start)
                continue;
            result.Add(new DashaNode(lord, fullStart, fullStart < parent.Start ? parent.Start : fullStart, end));
        }

        return result;
    }

    private static Duration YearsDuration(double years) =>
        Duration.FromSeconds(years * VimshottariDasha.DaysPerDashaYear * 86400.0);
}
