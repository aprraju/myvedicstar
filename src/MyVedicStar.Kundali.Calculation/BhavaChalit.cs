namespace MyVedicStar.Kundali.Calculation;

/// <summary>
/// Bhava Chalit: the twelve bhavas as arcs of longitude (start/sandhi, madhya, end), the grahas each arc holds, and the
/// degree-based drishti each graha casts on every bhava madhya.
/// </summary>
/// <remarks>
/// <para><b>House frame: equal bhavas from the Lagna degree.</b> This is the module's documented production house
/// frame (<see cref="ShadbalaChart.MidheavenLongitude"/> is null in production), the same one Bhava Bala and Dig Bala
/// are computed in: the Lagna sphuta is the madhya of the 1st bhava and each later madhya is 30 degrees on. Each bhava
/// begins at the sandhi half-way between its madhya and the previous one, i.e. 15 degrees before its madhya, and ends at
/// the next sandhi. Sripati (quadrant trisection between Lagna and midheaven, B.V. Raman, "A Manual of Hindu
/// Astrology") is NOT used: the engine does not publish a midheaven, and a Chalit in a different frame from Bhava Bala
/// would make the two sections disagree about which bhava a graha strengthens.</para>
/// <para><b>Chalit placement.</b> A graha belongs to the bhava whose [start, end) arc holds its longitude, so a graha in
/// the last 15 degrees before the next madhya's sandhi moves on a bhava relative to its whole-sign house.</para>
/// <para><b>Drishti on bhava madhya.</b> BPHS ch. 26 (Graha Drishti) sphuta drishti in virupas (0-60), with the full
/// special aspects of Mars, Jupiter and Saturn - the same rule Drik Bala and Bhava Drishti Bala use
/// (<see cref="ShadbalaDrishti"/>), so this table is exactly the input to Bhava Drishti Bala. The seven classical
/// grahas only: BPHS 26 gives no sphuta drishti for Rahu and Ketu, so they are reported unsupported rather than
/// zero.</para>
/// </remarks>
public static class BhavaChalit
{
    /// <summary>Identifies the house frame and drishti rule. Changes only with a new version.</summary>
    public const string RulesVersion = "bhava-chalit-equal-lagna-1";

    /// <summary>The drishti rule set.</summary>
    /// <remarks>-2: Saturn's drishti 60-90 degrees ahead follows BPHS 26.10 (60 less half the excess) instead of
    /// "+45", which exceeded the 60-virupa full aspect (see <see cref="ShadbalaDrishti.Value"/>).</remarks>
    public const string DrishtiRulesVersion = "drishti-bphs-26-sphuta-2";

    /// <summary>The grahas BPHS 26 gives a sphuta drishti for.</summary>
    public static readonly IReadOnlyList<string> AspectingPlanets =
        ["Sun", "Moon", "Mars", "Mercury", "Jupiter", "Venus", "Saturn"];

    /// <summary>One bhava as an arc of sidereal longitude, with the grahas inside it.</summary>
    public sealed record Bhava(int Number, double Start, double Mid, double End, IReadOnlyList<string> Planets);

    /// <summary>One graha's drishti on the twelve madhyas, index 0 = the 1st bhava.</summary>
    public sealed record Aspect(string Planet, bool IsBenefic, IReadOnlyList<double> Virupas);

    /// <summary>The twelve bhavas for a Lagna and the grahas' longitudes (any subset of grahas may be given).</summary>
    public static IReadOnlyList<Bhava> Bhavas(double ascendant, IReadOnlyDictionary<string, double> longitudeByGraha)
    {
        ArgumentNullException.ThrowIfNull(longitudeByGraha);

        var bhavas = new Bhava[12];
        for (var index = 0; index < 12; index++)
        {
            var mid = KundaliEngine.Normalize(ascendant + (30.0 * index));
            var start = KundaliEngine.Normalize(mid - 15.0);
            var end = KundaliEngine.Normalize(mid + 15.0);
            var planets = longitudeByGraha
                .Where(pair => KundaliEngine.Normalize(pair.Value - start) < 30.0)
                .Select(pair => pair.Key)
                .ToArray();
            bhavas[index] = new Bhava(index + 1, start, mid, end, planets);
        }

        return bhavas;
    }

    /// <summary>
    /// Sphuta drishti of each of the seven grahas on each bhava madhya, with its benefic/malefic nature in this chart.
    /// </summary>
    /// <exception cref="ArgumentException">A longitude for one of the seven grahas is missing.</exception>
    public static IReadOnlyList<Aspect> AspectsOnMadhyas(double ascendant,
        IReadOnlyDictionary<string, double> longitudeByPlanet)
    {
        ArgumentNullException.ThrowIfNull(longitudeByPlanet);
        foreach (var planet in AspectingPlanets)
        {
            if (!longitudeByPlanet.ContainsKey(planet))
                throw new ArgumentException($"Missing longitude for '{planet}'.", nameof(longitudeByPlanet));
        }

        return AspectingPlanets
            .Select(planet => new Aspect(
                planet,
                ShadbalaDrishti.IsBenefic(planet, longitudeByPlanet),
                Enumerable.Range(0, 12)
                    .Select(index => ShadbalaDrishti.Value(planet, longitudeByPlanet[planet],
                        KundaliEngine.Normalize(ascendant + (30.0 * index))))
                    .ToArray()))
            .ToArray();
    }
}
