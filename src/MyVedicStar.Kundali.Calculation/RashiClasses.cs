namespace MyVedicStar.Kundali.Calculation;

/// <summary>
/// The Moon-sign classes that both the Avakhada table and Ashtakoota matching read: varna and vashya. One table, so
/// the identity a chart shows and the class a match scores can never disagree.
/// </summary>
/// <remarks>
/// <para><b>Varna</b>: BPHS ch. 4.6-24 (Santhanam) gives the caste of the signs by triplicity: water Brahmin, fire
/// Kshatriya, earth Vaishya, air Shudra (Aries, Leo, Sagittarius royal; Taurus, Virgo business; Cancer, Scorpio
/// Brahmin; Libra, Aquarius Sudra; the three it leaves unstated follow the same cycle). This is also the varna every
/// koota table uses.</para>
/// <para><b>Vashya</b>: the five koota classes of Muhurta Chintamani, Vivaha Prakarana sl. 23 ("hitva mrigendram
/// nararashi-vashyah ..."), which singles the lion (Leo) out as wild: Chatushpada (Aries, Taurus, second half of
/// Sagittarius, first half of Capricorn), Manava (Gemini, Virgo, Libra, Aquarius, first half of Sagittarius),
/// Jalachara (Cancer, Pisces, second half of Capricorn), Vanachara (Leo) and Keeta (Scorpio). The half-sign split of
/// Sagittarius and Capricorn is also BPHS 4.17-20.</para>
/// </remarks>
public static class RashiClasses
{
    private static readonly string[] Varnas = ["Kshatriya", "Vaishya", "Shudra", "Brahmin"];

    /// <summary>Varna of a sign (0 = Aries).</summary>
    public static string VarnaOf(int sign) => Varnas[Wrap(sign) % 4];

    /// <summary>Rank of a varna for the Varna koota: Brahmin 3, Kshatriya 2, Vaishya 1, Shudra 0.</summary>
    public static int VarnaRank(int sign) => VarnaOf(sign) switch
    {
        "Brahmin" => 3,
        "Kshatriya" => 2,
        "Vaishya" => 1,
        _ => 0,
    };

    /// <summary>Vashya class of a sidereal longitude, with the half-sign rule for Sagittarius and Capricorn.</summary>
    public static string VashyaOf(double siderealLongitude)
    {
        var longitude = ((siderealLongitude % 360.0) + 360.0) % 360.0;
        var sign = (int)Math.Floor(longitude / 30.0) % 12;
        return VashyaOf(sign, longitude - (sign * 30.0));
    }

    /// <summary>Vashya class of a sign and the degrees travelled in it.</summary>
    public static string VashyaOf(int sign, double degreeInSign)
    {
        var firstHalf = degreeInSign < 15.0;
        return Wrap(sign) switch
        {
            0 or 1 => "Chatushpada",
            2 or 5 or 6 or 10 => "Manava",
            3 or 11 => "Jalachara",
            4 => "Vanachara",
            7 => "Keeta",
            8 => firstHalf ? "Manava" : "Chatushpada",
            _ => firstHalf ? "Chatushpada" : "Jalachara",
        };
    }

    private static int Wrap(int sign) => ((sign % 12) + 12) % 12;
}
