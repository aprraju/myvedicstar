using NodaTime;

namespace MyVedicStar.Kundali.Calculation;

/// <summary>
/// Sub-period decomposition of a Vimshottari mahadasha into antara and pratyantar levels.
/// </summary>
/// <remarks>
/// <para>Both levels follow the same rule: a sub-period sequence starts at the sub-lord corresponding to the parent's
/// own lord, and each sub-period lasts <c>parentDuration * (subLordYears / 120)</c>. That is the standard proportional
/// subdivision, and it is applied identically at each level rather than re-derived.</para>
/// <para>Sub-periods are half-open [start, end) and contiguous within their parent, and the last sub-period ends
/// exactly at the parent's end. Accumulated floating-point error is therefore absorbed by the final entry rather than
/// left to drift, so a child sequence can never extend beyond its parent.</para>
/// </remarks>
public static class VimshottariSubPeriods
{
    /// <summary>Sub-periods one level down: antara within a mahadasha, pratyantar within an antara.</summary>
    public static IReadOnlyList<VimshottariSubPeriod> Build(string parentLord, Instant start, Instant end)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(parentLord);

        if (end <= start)
            return [];

        var parentYears = VimshottariDasha.YearsOf(parentLord);
        var startIndex = VimshottariDasha.IndexOf(parentLord);

        // A parent period that is a remainder is still split proportionally from its own start: the elapsed portion
        // belongs to a previous mahadasha and is not represented here.
        var parentDays = (end - start).TotalDays;
        var lords = VimshottariDasha.Lords;

        var result = new List<VimshottariSubPeriod>(lords.Count);
        var cursorDays = 0.0;

        for (var step = 0; step < lords.Count; step++)
        {
            var lord = lords[(startIndex + step) % lords.Count];
            var share = VimshottariDasha.YearsOf(lord) / VimshottariDasha.CycleYears;

            // The final sub-period takes whatever remains, so rounding cannot leave a gap or overflow past the parent.
            var subDays = step == lords.Count - 1
                ? parentDays - cursorDays
                : parentDays * share;

            var subStart = cursorDays == 0.0 ? start : start + Duration.FromDays(cursorDays);
            var subEnd = step == lords.Count - 1 ? end : start + Duration.FromDays(cursorDays + subDays);

            result.Add(new VimshottariSubPeriod(lord, subStart, subEnd));
            cursorDays += subDays;
        }

        return result;
    }

    /// <summary>
    /// The full path containing <paramref name="at"/>, outermost first: mahadasha, antara, pratyantar and sookshma.
    /// </summary>
    /// <remarks>
    /// Returns empty when the instant lies outside every mahadasha, never a partial path. Delegates to
    /// <see cref="DashaDrillDown"/> so the balance at birth is handled once: the first mahadasha's sub-periods are those
    /// of its full term, cut at birth.
    /// </remarks>
    public static IReadOnlyList<VimshottariSubPeriod> PathAt(IReadOnlyList<VimshottariPeriod> mahadashas,
        Instant at) =>
        DashaDrillDown.PathAt(DashaDrillDown.VimshottariRoots(mahadashas), at, DashaDrillDown.VimshottariChildren,
                DashaDrillDown.VimshottariLevels)
            .Select(node => new VimshottariSubPeriod(node.Lord, node.Start, node.End))
            .ToArray();
}

/// <summary>One sub-period. The level is implied by position in the returned sequence, not stored.</summary>
public sealed record VimshottariSubPeriod(string Lord, Instant StartUtc, Instant EndUtc);
