using MyVedicStar.Kundali.Shared;

namespace MyVedicStar.Kundali.Business;

/// <summary>One natal graha the engine published: its sidereal longitude and, when the provider stated it, its motion.</summary>
internal sealed record NatalGraha(string Name, double Longitude, bool? Retrograde);

/// <summary>One natal graha the engine withheld, with the capability reason a reader can act on.</summary>
internal sealed record WithheldNatalGraha(string Name, string Reason);

/// <summary>
/// The natal grahas the planets and charts sections may place: every graha the engine published, and every other one
/// named with its reason.
/// </summary>
/// <remarks>
/// <para><b>One reading of the engine result.</b> The planets section and every divisional chart read the same set from
/// here, so a graha cannot appear in Planetary detail and be missing from the D9 (or the reverse).</para>
/// <para><b>Sun and Moon come from the dedicated Sun/Moon port</b> (<see cref="KundaliEngineResult.SiderealSunLongitude"/>,
/// <see cref="KundaliEngineResult.SiderealMoonLongitude"/>), the same values the overview signs and the dashas use, so
/// those sections cannot disagree about a luminary. Their motion is taken from the graha surface's row when present.
/// The other seven come only from <see cref="KundaliEngineResult.GrahaPositions"/>, i.e. through the engine's checked-in
/// reference gate: a graha that gate withheld stays withheld here, with the engine's reason.</para>
/// </remarks>
internal static class NatalGrahaPlacements
{
    /// <summary>The nine grahas, in the order the product publishes them.</summary>
    internal static readonly IReadOnlyList<string> All =
        ["Sun", "Moon", "Mars", "Mercury", "Jupiter", "Venus", "Saturn", "Rahu", "Ketu"];

    /// <summary>Engine gap path for the whole graha section, and the prefix of each graha's own gap.</summary>
    private const string GrahaGapPath = "GrahaPositions";

    /// <summary>Splits the engine result into published and withheld grahas, both in publication order.</summary>
    internal static (IReadOnlyList<NatalGraha> Published, IReadOnlyList<WithheldNatalGraha> Withheld) From(
        KundaliEngineResult engine)
    {
        ArgumentNullException.ThrowIfNull(engine);

        var rows = (engine.GrahaPositions ?? [])
            .GroupBy(row => row.Graha, StringComparer.Ordinal)
            .ToDictionary(group => group.Key, group => group.First(), StringComparer.Ordinal);

        var published = new List<NatalGraha>(All.Count);
        var withheld = new List<WithheldNatalGraha>();

        foreach (var graha in All)
        {
            rows.TryGetValue(graha, out var row);
            var longitude = graha switch
            {
                "Sun" => engine.SiderealSunLongitude,
                "Moon" => engine.SiderealMoonLongitude,
                _ => row?.SiderealLongitude,
            };

            if (longitude is { } value)
                published.Add(new NatalGraha(graha, value, row?.Retrograde));
            else
                withheld.Add(new WithheldNatalGraha(graha, WithheldReason(engine, graha)));
        }

        return (published, withheld);
    }

    /// <summary>
    /// Why a graha has no longitude, from the engine's own gaps. The Sun and Moon keep their historical
    /// <c>unvalidated-reference</c> answer (a withheld luminary must not tell the reader to fix a birth time that may be
    /// correct); the other seven echo the engine: its per-graha gap, else its whole-section gap, else
    /// <c>engine-unavailable</c> when the engine produced no graha surface at all.
    /// </summary>
    private static string WithheldReason(KundaliEngineResult engine, string graha)
    {
        if (graha is "Sun" or "Moon")
            return KundaliUnsupportedReasons.UnvalidatedReference;

        var gap = engine.Gaps.FirstOrDefault(candidate => candidate.Path == $"{GrahaGapPath}.{graha}")
                  ?? engine.Gaps.FirstOrDefault(candidate => candidate.Path == GrahaGapPath);

        return gap?.Reason switch
        {
            KundaliEngineReasons.UnvalidatedReference => KundaliUnsupportedReasons.UnvalidatedReference,
            KundaliEngineReasons.RequiresExactBirthTime => KundaliUnsupportedReasons.RequiresExactBirthTime,
            _ => KundaliUnsupportedReasons.EngineUnavailable,
        };
    }

    /// <summary>
    /// Degrees elapsed within the sign, truncated (never rounded) to four decimals so a graha at 29.99996° stays in its
    /// sign at 29.9999 instead of being printed as 30.0000, which the UI contract rejects (<c>degree &lt; 30</c>).
    /// </summary>
    internal static decimal DegreeWithinSign(double siderealLongitude)
    {
        var within = siderealLongitude - (Math.Floor(siderealLongitude / 30.0) * 30.0);
        return Math.Round((decimal)within, 4, MidpointRounding.ToZero);
    }
}
