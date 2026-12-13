namespace MyVedicDay.Astronomy;

/// <summary>
/// Years for which the ephemeris and ΔT model are verified. A property of the algorithms, not a deployment setting:
/// every module validates requested dates against it.
/// </summary>
/// <remarks>
/// <para>
/// <b>1800–2050 — the interval the astronomical elements are actually fitted to.</b> The planetary positions come from
/// the JPL/Standish Keplerian elements (table 1), which JPL states are fitted to 1800–2050 AD and are
/// "not valid outside the given time-interval over which they were fit". The previous claim of 1900–2100 put the last
/// 50 supported years outside the element fit, where the source documents no bound at all — measured in api#282,
/// Saturn's residuals there run to −1292″, against −562″ to +521″ inside the fit.
/// </para>
/// <para>
/// This is the <b>single authority</b> for the supported span. Every provider — including the higher-precision SPICE
/// one — refuses dates outside it rather than exposing a different range to callers. A provider whose own ephemeris
/// span is wider (DE440 covers 1800–2200) does not widen this: the product supports what it can verify end to end.
/// </para>
/// </remarks>
public static class SupportedDates
{
    public const int MinYear = 1800;
    public const int MaxYear = 2050;

    /// <summary>Whether <paramref name="year"/> falls inside the supported span.</summary>
    public static bool IsSupportedYear(int year) => year >= MinYear && year <= MaxYear;
}
