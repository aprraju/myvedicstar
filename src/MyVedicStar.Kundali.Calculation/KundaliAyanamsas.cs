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
/// <para><b>lahiri</b> keeps the host's injected Lahiri, exactly as before. <b>raman</b> and <b>krishnamurti</b> use the
/// astronomy package's definitions (J1900.0 epoch values carried by the IAU 1976 general precession; mean values agree
/// with Swiss Ephemeris to within 1.5″ from 1900 to 2050 per the package's tests).</para>
/// <para><b>true-chitra</b> (Spica at exactly 180° of apparent longitude) has no validated definition in the astronomy
/// package, so it is calculated as Lahiri (the Chitrapaksha ayanamsa the 1956 committee fixed from Spica) and the result
/// is labelled <c>lahiri</c>: the published name always matches what was actually used.</para>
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
        _ => Lahiri,
    };

    /// <summary>The definition to calculate with: the host's Lahiri, or the package's Raman / Krishnamurti.</summary>
    public static IAyanamsa Resolve(IAyanamsa lahiri, string? setting)
    {
        ArgumentNullException.ThrowIfNull(lahiri);
        return Effective(setting) switch
        {
            Raman => RamanAyanamsa,
            Krishnamurti => KrishnamurtiAyanamsa,
            _ => lahiri,
        };
    }

    private static readonly IAyanamsa RamanAyanamsa = new Fixed(AyanamsaKind.Raman);
    private static readonly IAyanamsa KrishnamurtiAyanamsa = new Fixed(AyanamsaKind.Krishnamurti);

    /// <summary>A package definition. The package takes TT; at UT the difference is ΔT × 50″/yr, far below an arcsecond.</summary>
    private sealed class Fixed(AyanamsaKind kind) : IAyanamsa
    {
        public double GetDegrees(double julianDayUt) => AyanamsaFormula.For(kind, julianDayUt);
    }
}
