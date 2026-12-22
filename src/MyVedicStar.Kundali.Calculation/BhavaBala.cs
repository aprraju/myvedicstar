namespace MyVedicStar.Kundali.Calculation;

/// <summary>
/// Bhava Bala: the strength of the twelve houses (BPHS ch. 27 v. 26-29; B.V. Raman, "Graha and Bhava Balas").
/// </summary>
/// <remarks>
/// <para>Three components, in virupas, reported in rupas:</para>
/// <list type="bullet">
/// <item><b>Adhipati</b> (Bhavadhipati Bala): the Shadbala total of the house's lord.</item>
/// <item><b>Dig</b> (Bhava Dig Bala): the distance of the bhava madhya from the point where its sign is weakest,
/// divided by 3 (60 at the strong point). BPHS 27.26-28 (Santhanam) groups the signs: Gemini, Virgo, Libra, Aquarius
/// and the first half of Sagittarius are measured from the 7th (strong in the 1st); Aries, Taurus, Leo, the first half
/// of Capricorn and the second half of Sagittarius from the 4th (strong in the 10th); Cancer and Scorpio from the 1st
/// (strong in the 7th); the second half of Capricorn and Pisces from the 10th (strong in the 4th). Raman places
/// Cancer with the watery signs (strong in the 4th); BPHS's grouping is followed and this is the one point where the
/// two disagree.</item>
/// <item><b>Drishti</b> (Bhava Drishti Bala): the degree-based drishti each of the seven planets casts on the bhava
/// madhya, a quarter added for a benefic and subtracted for a malefic, except that the drishti of Jupiter and Mercury
/// is taken whole (BPHS 27.29: "Guru and Budh add their full drishti"), signed by their nature in the chart.</item>
/// </list>
/// <para><b>House frame.</b> Houses are the owner-approved whole-sign houses: house n is the n-th sign from the
/// ascendant's sign and its madhya is the ascendant's degree in that sign (equal houses from the ascendant). BPHS
/// 27.30-31's occupation and day/night additions are not part of Raman's three-component scheme and are not added.</para>
/// <para><b>Withheld houses.</b> A house whose lord's Shadbala is incomplete has no honest Adhipati Bala, so the house
/// is omitted and named in the gaps rather than summed from a partial total.</para>
/// </remarks>
public static class BhavaBala
{
    /// <summary>Component names, in output order.</summary>
    public static readonly IReadOnlyList<string> Components = ["Adhipati", "Dig", "Drishti"];

    /// <summary>One house's strength. Component values and the total are in rupas.</summary>
    public sealed record House(int Number, int Sign, IReadOnlyDictionary<string, double> Components, double TotalRupas)
    {
        /// <summary>1 = strongest house by total. Null unless all twelve houses are computed.</summary>
        public int? Rank { get; init; }
    }

    /// <summary>The Bhava Bala section: computed houses and the reason for each one that is not.</summary>
    public sealed record Result(IReadOnlyList<House> Houses, IReadOnlyList<Shadbala.Gap> Gaps);

    /// <summary>
    /// Computes Bhava Bala from the same chart Shadbala was computed from, and that Shadbala result.
    /// </summary>
    public static Result Compute(ShadbalaChart chart, Shadbala.Result shadbala)
    {
        ArgumentNullException.ThrowIfNull(chart);
        ArgumentNullException.ThrowIfNull(shadbala);

        if (chart.AscendantLongitude is not { } ascendant)
        {
            return new Result([], [new Shadbala.Gap(nameof(BhavaBala),
                chart.AscendantWithheldReason ?? KundaliCalculationReasons.UnvalidatedReference)]);
        }

        var madhyas = ShadbalaHouses.Madhyas(ascendant, chart.MidheavenLongitude);
        var ascendantSign = KundaliEngine.SignOf(ascendant);
        var strengthByPlanet = shadbala.Planets.ToDictionary(planet => planet.Planet, StringComparer.Ordinal);
        var houses = new List<House>(12);
        var gaps = new List<Shadbala.Gap>();

        for (var index = 0; index < 12; index++)
        {
            var sign = (ascendantSign + index) % 12;
            var lord = strengthByPlanet[PlanetaryDignity.SignRuler(sign)];
            if (!lord.IsComplete)
            {
                gaps.Add(new Shadbala.Gap($"{nameof(BhavaBala)}/{index + 1}",
                    shadbala.Gaps.FirstOrDefault(gap => lord.ComponentsWithheld.Contains(gap.Path))?.Reason
                    ?? KundaliCalculationReasons.NotImplemented));
                continue;
            }

            var adhipati = lord.TotalRupas * Shadbala.VirupasPerRupa;
            var dig = Dig(index, madhyas);
            var drishti = Drishti(madhyas[index], chart.LongitudeByPlanet);
            var components = new Dictionary<string, double>(StringComparer.Ordinal)
            {
                ["Adhipati"] = adhipati / Shadbala.VirupasPerRupa,
                ["Dig"] = dig / Shadbala.VirupasPerRupa,
                ["Drishti"] = drishti / Shadbala.VirupasPerRupa,
            };
            houses.Add(new House(index + 1, sign, components, (adhipati + dig + drishti) / Shadbala.VirupasPerRupa));
        }

        if (houses.Count == 12)
        {
            houses = houses
                .Select(house => house with
                {
                    Rank = 1 + houses.Count(other => other.TotalRupas > house.TotalRupas)
                })
                .ToList();
        }

        return new Result(houses, gaps);
    }

    /// <summary>Bhava Dig Bala in virupas: distance of the madhya from its weak house's madhya, divided by 3.</summary>
    internal static double Dig(int houseIndex, double[] madhyas)
    {
        var madhya = madhyas[houseIndex];
        var weakHouse = WeakHouse(KundaliEngine.SignOf(madhya), KundaliEngine.Normalize(madhya) % 30.0 < 15.0);
        return PlanetaryDignity.AngularSeparation(madhya, madhyas[weakHouse - 1]) / 3.0;
    }

    /// <summary>The house a sign is measured from (BPHS 27.26-28): the house opposite the one where it is strongest.</summary>
    private static int WeakHouse(int sign, bool firstHalf) => sign switch
    {
        2 or 5 or 6 or 10 => 7,                     // Gemini, Virgo, Libra, Aquarius: human, strong in the 1st
        8 => firstHalf ? 7 : 4,                     // Sagittarius: human, then quadruped
        0 or 1 or 4 => 4,                           // Aries, Taurus, Leo: quadruped, strong in the 10th
        9 => firstHalf ? 4 : 10,                    // Capricorn: quadruped, then watery
        3 or 7 => 1,                                // Cancer, Scorpio: strong in the 7th
        _ => 10                                     // Pisces: watery, strong in the 4th
    };

    /// <summary>Bhava Drishti Bala in virupas on one madhya.</summary>
    internal static double Drishti(double madhya, IReadOnlyDictionary<string, double> longitudes)
    {
        var total = 0.0;
        foreach (var planet in Shadbala.ScoredPlanets)
        {
            var drishti = ShadbalaDrishti.Value(planet, longitudes[planet], madhya);
            var sign = ShadbalaDrishti.IsBenefic(planet, longitudes) ? 1.0 : -1.0;
            var share = planet is "Jupiter" or "Mercury" ? 1.0 : 0.25;
            total += sign * share * drishti;
        }

        return total;
    }
}
