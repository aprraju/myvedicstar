using MyVedicStar.Astronomy.Calculation;
using MyVedicStar.Astronomy.Core;
using AyanamsaFormula = MyVedicStar.Astronomy.Coordinates.Ayanamsa;
namespace MyVedicStar.Kundali.Calculation;

/// <summary>
/// The account's ayanamsa choice (Settings: lahiri, raman, krishnamurti, true-chitra) turned into the definition every
/// Kundali section calculates with. One place, so the natal chart, the vargas, transits, strengths and special points
/// can never disagree about which zodiac they were read in.
/// </summary>
/// <remarks>
/// <para><b>lahiri</b> keeps the host's injected Lahiri, exactly as before. <b>raman</b>, <b>krishnamurti</b> and
/// <b>true-chitra</b> use the astronomy package's definitions (mean of date). True Chitra holds Spica at 180° sidereal
/// from its Hipparcos catalogue place and matches Swiss Ephemeris SE_SIDM_TRUE_CITRA to within 0.3″ 1900-2050
/// (astronomy 1.27.0 tests).</para>
/// </remarks>
public static class KundaliAyanamsas
{
    public const string Lahiri = "lahiri";
    public const string Raman = "raman";
    public const string Krishnamurti = "krishnamurti";
    public const string TrueChitra = "true-chitra";

    /// <summary>The ayanamsa a section is actually calculated in, for a Settings value; unknown or empty means Lahiri.</summary>
    public static string Effective(string? setting) => setting?.Trim().ToLowerInvariant() switch
    {
        Raman => Raman,
        Krishnamurti => Krishnamurti,
        TrueChitra => TrueChitra,
        _ => Lahiri,
    };

    /// <summary>The definition to calculate with: the host's Lahiri, or the package's Raman / Krishnamurti / True Chitra.</summary>
    public static IAyanamsa Resolve(IAyanamsa lahiri, string? setting)
    {
        ArgumentNullException.ThrowIfNull(lahiri);
        return Effective(setting) switch
        {
            Raman => RamanAyanamsa,
            Krishnamurti => KrishnamurtiAyanamsa,
            TrueChitra => TrueChitraAyanamsa,
            _ => lahiri,
        };
    }

    private static readonly IAyanamsa RamanAyanamsa = new Fixed(AyanamsaKind.Raman);
    private static readonly IAyanamsa KrishnamurtiAyanamsa = new Fixed(AyanamsaKind.Krishnamurti);
    private static readonly IAyanamsa TrueChitraAyanamsa = new Fixed(AyanamsaKind.TrueChitra);

    /// <summary>A package definition. The package takes TT; at UT the difference is ΔT × 50″/yr, far below an arcsecond.</summary>
    private sealed class Fixed(AyanamsaKind kind) : IAyanamsa
    {
        public double GetDegrees(double julianDayUt) => AyanamsaFormula.For(kind, julianDayUt);
    }
}
