namespace MyVedicStar.Kundali.Calculation;

/// <summary>
/// Ashtakavarga: per-planet (bhinnashtakavarga) and aggregate (sarvashtakavarga) benefic-point tables.
/// </summary>
/// <remarks>
/// <para><b>Scope limit, stated up front.</b> The contribution tables below are the classical Parashari benefic-place
/// tables, encoded as data. They are versioned and cited because a wrong table produces plausible-looking numbers -
/// which is the most dangerous kind of error in an interpretation-heavy system.</para>
/// <para>The defining structural invariant is that the two levels agree: for every sign, the sum of the eight bhinnas
/// equals the sarva value. A mismatch is a calculation defect, not a presentation issue, so it is asserted rather than
/// tolerated.</para>
/// <para><b>Edition: Brihat Parashara Hora Shastra.</b> The owner chose BPHS as the standard edition. Every table below
/// is BPHS chapter 66 ("Ashtakavarga") as translated by R. Santhanam (Ranjan Publications, vol. 2), rekhaprada slokas:
/// Sun 43-45, Moon 46-48, Mars 49-50, Mercury 51-52, Jupiter 53-55, Venus 56-58, Saturn 59-60. Those slokas list, house
/// by house, which reference points give a rekha (benefic point); the tables are that list transposed to "houses per
/// reference". The per-planet totals are the classical Sun 48, Moon 49, Mars 39, Mercury 54, Jupiter 56, Venus 52,
/// Saturn 39, and the Sarvashtakavarga grand total is 337 for every chart.</para>
/// <para>Where BPHS differs from the later Phaladeepika / B.V. Raman tables, BPHS is followed: in the Moon's
/// Ashtakavarga the Moon (not Mars) gives the 9th and Jupiter gives the 2nd (not the 12th) - sloka 46-48 says "Jupiter
/// and Mars in the 2nd ... Venus and the Moon in the 9th ... No planet is Rekhaprada in the 12th"; in Venus's
/// Ashtakavarga Mars gives 3, 4, 6, 9, 11, 12 - sloka 56-58 lists Mars in the 3rd, 4th, 6th, 9th, 11th and 12th and not
/// in the 5th or the 8th. Version 1 mixed the two traditions (Moon 50, Venus 53, total 339).</para>
/// </remarks>
public static class Ashtakavarga
{
    /// <summary>Identifies the exact table set used. Persisted with every result so a later table change is visible.</summary>
    public const string RulesVersion = "ashtakavarga-bphs-2";

    /// <summary>
    /// Sarvashtakavarga strength threshold: a sign with fewer bindus is weak. 28 is the classical mark (337 bindus over
    /// twelve signs averages just over 28); B.V. Raman, "Ashtakavarga System of Prediction", treats signs above 28 as
    /// favourable and those below as unfavourable.
    /// </summary>
    public const int SarvaStrongThreshold = 28;

    /// <summary>The seven planets that contribute bindus. The nodes do not, and the Sun and Moon are not scored.</summary>
    public static readonly IReadOnlyList<string> ScoredPlanets =
        ["Sun", "Moon", "Mars", "Mercury", "Jupiter", "Venus", "Saturn"];

    /// <summary>
    /// Bhinnashtakavarga tables: for each scored planet, the houses counted from each of the eight reference points
    /// (the seven planets plus the ascendant) that receive a bindu.
    /// </summary>
    /// <remarks>
    /// Houses are one-based offsets from the reference sign, matching the classical presentation (1st = same sign).
    /// Storing them as house offsets rather than absolute signs keeps the table independent of any chart.
    /// </remarks>
    private static readonly Dictionary<string, Dictionary<string, int[]>> Tables = new(StringComparer.Ordinal)
    {
        ["Sun"] = new(StringComparer.Ordinal)
        {
            ["Sun"] = [1, 2, 4, 7, 8, 9, 10, 11],
            ["Moon"] = [3, 6, 10, 11],
            ["Mars"] = [1, 2, 4, 7, 8, 9, 10, 11],
            ["Mercury"] = [3, 5, 6, 9, 10, 11, 12],
            ["Jupiter"] = [5, 6, 9, 11],
            ["Venus"] = [6, 7, 12],
            ["Saturn"] = [1, 2, 4, 7, 8, 9, 10, 11],
            ["Ascendant"] = [3, 4, 6, 10, 11, 12]
        },
        ["Moon"] = new(StringComparer.Ordinal)
        {
            ["Sun"] = [3, 6, 7, 8, 10, 11],
            ["Moon"] = [1, 3, 6, 7, 9, 10, 11],
            // BPHS 66.46-48: Mars is not among those in the 9th ("Venus and the Moon in the 9th").
            ["Mars"] = [2, 3, 5, 6, 10, 11],
            ["Mercury"] = [1, 3, 4, 5, 7, 8, 10, 11],
            ["Jupiter"] = [1, 2, 4, 7, 8, 10, 11],
            ["Venus"] = [3, 4, 5, 7, 9, 10, 11],
            ["Saturn"] = [3, 5, 6, 11],
            ["Ascendant"] = [3, 6, 10, 11]
        },
        ["Mars"] = new(StringComparer.Ordinal)
        {
            ["Sun"] = [3, 5, 6, 10, 11],
            ["Moon"] = [3, 6, 11],
            ["Mars"] = [1, 2, 4, 7, 8, 10, 11],
            ["Mercury"] = [3, 5, 6, 11],
            ["Jupiter"] = [6, 10, 11, 12],
            ["Venus"] = [6, 8, 11, 12],
            ["Saturn"] = [1, 4, 7, 8, 9, 10, 11],
            ["Ascendant"] = [1, 3, 6, 10, 11]
        },
        ["Mercury"] = new(StringComparer.Ordinal)
        {
            ["Sun"] = [5, 6, 9, 11, 12],
            ["Moon"] = [2, 4, 6, 8, 10, 11],
            ["Mars"] = [1, 2, 4, 7, 8, 9, 10, 11],
            ["Mercury"] = [1, 3, 5, 6, 9, 10, 11, 12],
            ["Jupiter"] = [6, 8, 11, 12],
            ["Venus"] = [1, 2, 3, 4, 5, 8, 9, 11],
            ["Saturn"] = [1, 2, 4, 7, 8, 9, 10, 11],
            ["Ascendant"] = [1, 2, 4, 6, 8, 10, 11]
        },
        ["Jupiter"] = new(StringComparer.Ordinal)
        {
            ["Sun"] = [1, 2, 3, 4, 7, 8, 9, 10, 11],
            ["Moon"] = [2, 5, 7, 9, 11],
            ["Mars"] = [1, 2, 4, 7, 8, 10, 11],
            ["Mercury"] = [1, 2, 4, 5, 6, 9, 10, 11],
            ["Jupiter"] = [1, 2, 3, 4, 7, 8, 10, 11],
            ["Venus"] = [2, 5, 6, 9, 10, 11],
            ["Saturn"] = [3, 5, 6, 12],
            ["Ascendant"] = [1, 2, 4, 5, 6, 7, 9, 10, 11]
        },
        ["Venus"] = new(StringComparer.Ordinal)
        {
            ["Sun"] = [8, 11, 12],
            ["Moon"] = [1, 2, 3, 4, 5, 8, 9, 11, 12],
            // BPHS 66.56-58: Mars in the 3rd, 4th, 6th, 9th, 11th and 12th; the 8th lists Venus, the Sun, the Moon,
            // Jupiter, the Ascendant and Saturn only.
            ["Mars"] = [3, 4, 6, 9, 11, 12],
            ["Mercury"] = [3, 5, 6, 9, 11],
            ["Jupiter"] = [5, 8, 9, 10, 11],
            ["Venus"] = [1, 2, 3, 4, 5, 8, 9, 10, 11],
            ["Saturn"] = [3, 4, 5, 8, 9, 10, 11],
            ["Ascendant"] = [1, 2, 3, 4, 5, 8, 9, 11]
        },
        ["Saturn"] = new(StringComparer.Ordinal)
        {
            ["Sun"] = [1, 2, 4, 7, 8, 10, 11],
            ["Moon"] = [3, 6, 11],
            ["Mars"] = [3, 5, 6, 10, 11, 12],
            ["Mercury"] = [6, 8, 9, 10, 11, 12],
            ["Jupiter"] = [5, 6, 11, 12],
            ["Venus"] = [6, 11, 12],
            ["Saturn"] = [3, 5, 6, 11],
            ["Ascendant"] = [1, 3, 4, 6, 10, 11]
        }
    };

    /// <summary>The reference points a bhinna is counted from: the seven planets plus the ascendant.</summary>
    private static readonly string[] References =
        ["Sun", "Moon", "Mars", "Mercury", "Jupiter", "Venus", "Saturn", "Ascendant"];

    /// <summary>Shaper than ScoredPlanets: the parts of the table a caller may enumerate.</summary>
    public static IReadOnlyList<string> ReferencePoints { get; } = References;

    /// <summary>
    /// Bhinnashtakavarga for one scored planet: twelve bindu counts, one per sign, indexed from Aries.
    /// </summary>
    /// <param name="planet">The scored planet.</param>
    /// <param name="signByReference">Sign index (0 = Aries) for each reference point, including the ascendant.</param>
    /// <exception cref="ArgumentException">An unknown planet, or a missing reference sign.</exception>
    public static int[] Bhinna(string planet, IReadOnlyDictionary<string, int> signByReference)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(planet);
        ArgumentNullException.ThrowIfNull(signByReference);

        if (!Tables.TryGetValue(planet, out var table))
            throw new ArgumentException($"'{planet}' is not a scored Ashtakavarga planet.", nameof(planet));

        var bindus = new int[12];

        foreach (var reference in References)
        {
            // A missing reference is an error, not a zero: silently scoring against 0 would produce a plausible but
            // wrong chart, which is worse than refusing.
            if (!signByReference.TryGetValue(reference, out var referenceSign))
            {
                throw new ArgumentException(
                    $"Missing sign for reference point '{reference}'; cannot score {planet}.", nameof(signByReference));
            }

            foreach (var house in table[reference])
            {
                // One-based classical houses; the 12th wraps to the same sign as the reference.
                var target = ((referenceSign + house - 1) % 12 + 12) % 12;
                bindus[target]++;
            }
        }

        return bindus;
    }

    /// <summary>
    /// Prastharashtakavarga for one scored planet: for each of the eight reference points, a 0/1 per sign (indexed from
    /// Aries) marking whether that reference gives the planet a bindu there. The bhinna is exactly the column sum.
    /// </summary>
    /// <remarks>Built from the same table rows as <see cref="Bhinna"/>, so the two cannot disagree.</remarks>
    public static IReadOnlyDictionary<string, int[]> Prastara(string planet,
        IReadOnlyDictionary<string, int> signByReference)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(planet);
        ArgumentNullException.ThrowIfNull(signByReference);

        if (!Tables.TryGetValue(planet, out var table))
            throw new ArgumentException($"'{planet}' is not a scored Ashtakavarga planet.", nameof(planet));

        var rows = new Dictionary<string, int[]>(StringComparer.Ordinal);
        foreach (var reference in References)
        {
            if (!signByReference.TryGetValue(reference, out var referenceSign))
            {
                throw new ArgumentException(
                    $"Missing sign for reference point '{reference}'; cannot score {planet}.", nameof(signByReference));
            }

            var row = new int[12];
            foreach (var house in table[reference])
                row[((referenceSign + house - 1) % 12 + 12) % 12] = 1;
            rows[reference] = row;
        }

        return rows;
    }

    /// <summary>
    /// Sarvashtakavarga: the twelve sign totals, each the sum of that sign's bindu across the seven scored planets.
    /// </summary>
    /// <remarks>
    /// Derived from the bhinnas rather than computed independently, so the two levels cannot disagree. That is the
    /// reconciliation the contract requires: an independent implementation would be able to drift, and a reader could
    /// not tell which number was wrong.
    /// </remarks>
    public static int[] Sarva(IReadOnlyDictionary<string, int[]> bhinnaByPlanet)
    {
        ArgumentNullException.ThrowIfNull(bhinnaByPlanet);

        var totals = new int[12];
        foreach (var planet in ScoredPlanets)
        {
            if (!bhinnaByPlanet.TryGetValue(planet, out var bindus))
            {
                throw new ArgumentException(
                    $"Missing bhinna for '{planet}'; sarva would be silently short.", nameof(bhinnaByPlanet));
            }

            if (bindus.Length != 12)
                throw new ArgumentException($"Bhinna for '{planet}' must have 12 entries.", nameof(bhinnaByPlanet));

            for (var sign = 0; sign < 12; sign++)
                totals[sign] += bindus[sign];
        }

        return totals;
    }

    /// <summary>
    /// The one-based houses, counted from <paramref name="reference"/>, in which it gives <paramref name="planet"/> a
    /// bindu - one row of the cited table, so a reader (or a test) can check a single cell against the sloka.
    /// </summary>
    public static IReadOnlyList<int> BeneficHouses(string planet, string reference)
    {
        if (!Tables.TryGetValue(planet, out var table))
            throw new ArgumentException($"'{planet}' is not a scored Ashtakavarga planet.", nameof(planet));
        if (!table.TryGetValue(reference, out var houses))
            throw new ArgumentException($"'{reference}' is not an Ashtakavarga reference point.", nameof(reference));

        return houses;
    }

    /// <summary>Total bindu count for one planet across all signs. A fixed value per planet, so it can be asserted.</summary>
    public static int Total(string planet)
    {
        if (!Tables.TryGetValue(planet, out var table))
            throw new ArgumentException($"'{planet}' is not a scored Ashtakavarga planet.", nameof(planet));

        return References.Sum(reference => table[reference].Length);
    }
}
