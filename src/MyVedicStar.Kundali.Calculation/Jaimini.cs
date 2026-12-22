namespace MyVedicStar.Kundali.Calculation;

/// <summary>One Chara karaka: its name, the graha holding it and that graha's degrees within its sign.</summary>
public sealed record JaiminiKaraka(string Karaka, string Graha, double DegreesInSign);

/// <summary>One Arudha pada: the house it is the pada of (1..12), the sign it falls in (0 = Aries), the lord counted
/// to, and whether one of the two exception rules moved it.</summary>
public sealed record ArudhaPada(int House, int Sign, string Lord, bool Exception);

/// <summary>The Jaimini points of one chart.</summary>
/// <param name="KarakamsaSign">The navamsa sign of the Atmakaraka (0 = Aries).</param>
public sealed record JaiminiPoints(IReadOnlyList<JaiminiKaraka> Karakas, int KarakamsaSign,
    IReadOnlyList<ArudhaPada> Padas);

/// <summary>
/// Jaimini's Chara karakas, Karakamsa and Arudha padas.
/// </summary>
/// <remarks>
/// <para><b>Karakas.</b> The seven-karaka scheme (Sun to Saturn, no Rahu) that K. N. Rao follows for Jaimini work and that
/// the engine's Chara dasha already uses: ranked by degrees travelled within the sign, highest first - Atmakaraka,
/// Amatyakaraka, Bhratrikaraka, Matrikaraka, Putrakaraka, Gnatikaraka, Darakaraka (Jaimini Upadesa Sutras 1.1.10-17).
/// An exact tie keeps the classical graha order; it is reported, never broken by a guess.</para>
/// <para><b>Karakamsa</b>: the navamsa sign of the Atmakaraka (Upadesa Sutras 1.2.1; BPHS ch. 33).</para>
/// <para><b>Arudha padas</b> (BPHS ch. 29, vv. 2-4): count from the house to its lord and as many again from the lord.
/// Exceptions: a pada falling in the house itself moves to the 10th from it; one falling in the 7th from the house moves to
/// the 4th from the house. A12 is the Upapada (UL). For Scorpio and Aquarius the lord is chosen as in K. N. Rao's Chara
/// dasha (<see cref="CharaDasha"/>): a co-lord in the sign yields to the other; both outside, the one with more planets
/// conjoined, then the exalted one, then the one further advanced in its sign; both inside, the sign itself.</para>
/// </remarks>
public static class Jaimini
{
    public static readonly IReadOnlyList<string> SevenKarakaGrahas =
        ["Sun", "Moon", "Mars", "Mercury", "Jupiter", "Venus", "Saturn"];

    public static readonly IReadOnlyList<string> KarakaNames =
    [
        "Atmakaraka", "Amatyakaraka", "Bhratrikaraka", "Matrikaraka", "Putrakaraka", "Gnatikaraka", "Darakaraka",
    ];

    /// <summary>Computes the karakas, Karakamsa and the twelve padas.</summary>
    /// <param name="longitudeByGraha">Sidereal longitudes of all nine grahas.</param>
    /// <param name="ascendant">The sidereal ascendant.</param>
    public static JaiminiPoints Compute(IReadOnlyDictionary<string, double> longitudeByGraha, double ascendant)
    {
        ArgumentNullException.ThrowIfNull(longitudeByGraha);

        var karakas = SevenKarakaGrahas
            .Select((graha, order) => (graha, order, degrees: KundaliEngine.Normalize(longitudeByGraha[graha]) % 30.0))
            .OrderByDescending(entry => entry.degrees)
            .ThenBy(entry => entry.order)
            .Select((entry, rank) => new JaiminiKaraka(KarakaNames[rank], entry.graha, entry.degrees))
            .ToArray();

        var karakamsa = DivisionalCharts.SignIn(9, longitudeByGraha[karakas[0].Graha]);

        var lagna = KundaliEngine.SignOf(ascendant);
        var padas = Enumerable.Range(1, 12)
            .Select(house => Pada(house, (lagna + house - 1) % 12, longitudeByGraha))
            .ToArray();

        return new JaiminiPoints(karakas, karakamsa, padas);
    }

    /// <summary>The Arudha of one house.</summary>
    public static ArudhaPada Pada(int house, int sign, IReadOnlyDictionary<string, double> longitudeByGraha)
    {
        ArgumentNullException.ThrowIfNull(longitudeByGraha);
        var lord = CharaDasha.LordOf(sign, longitudeByGraha);
        var lordSign = lord is null ? sign : KundaliEngine.SignOf(longitudeByGraha[lord]);
        var distance = ((lordSign - sign) + 12) % 12;
        var pada = (lordSign + distance) % 12;

        var exception = false;
        if (pada == sign)
        {
            pada = (sign + 9) % 12;
            exception = true;
        }
        else if (pada == (sign + 6) % 12)
        {
            pada = (sign + 3) % 12;
            exception = true;
        }

        return new ArudhaPada(house, pada, lord ?? PlanetaryDignity.SignRuler(sign), exception);
    }
}
