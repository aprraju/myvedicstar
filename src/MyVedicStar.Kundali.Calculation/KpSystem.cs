namespace MyVedicStar.Kundali.Calculation;

/// <summary>
/// The Krishnamurti (KP) ayanamsa: 22°21′50″ at 1900 January 0.5 (J1900), advanced by the general precession in
/// longitude - the definition Swiss Ephemeris ships as <c>SE_SIDM_KRISHNAMURTI</c> (sweph.h, mode 5), derived by
/// Robert Hand from K. S. Krishnamurti, <i>KP Reader I</i>, pp. 55-59, and stated there to reproduce Krishnamurti's own
/// 1840-2000 ayanamsa table.
/// </summary>
/// <remarks>
/// Mean ayanamsa (no nutation), the same kind as the engine's Lahiri, so a longitude moves from Lahiri to KP by adding
/// the difference of the two at the same instant. Checked against Swiss Ephemeris <c>swetest -ay5</c> (KpReferenceTests).
/// </remarks>
public static class KpAyanamsa
{
    /// <summary>J1900.0 (1899-12-31 12:00 TT).</summary>
    public const double EpochJulianDay = 2415020.0;

    /// <summary>The KP ayanamsa at the epoch: 360° − 337.636111° (sweph.h).</summary>
    public const double EpochDegrees = 360.0 - 337.636111;

    /// <summary>Name the section publishes, so a reader knows which definition was used.</summary>
    public const string Name = "Krishnamurti (KP Reader I; Swiss Ephemeris SE_SIDM_KRISHNAMURTI)";

    public static double Degrees(double julianDayUt) =>
        EpochDegrees + ((GeneralPrecessionArcSeconds(Centuries(julianDayUt))
                         - GeneralPrecessionArcSeconds(Centuries(EpochJulianDay))) / 3600.0);

    private static double Centuries(double julianDay) => (julianDay - 2451545.0) / 36525.0;

    /// <summary>General precession in longitude (Lieske et al. 1977, IAU 1976), the polynomial the engine's Lahiri
    /// ayanamsa uses, so the two differ by their epoch values and nothing else.</summary>
    private static double GeneralPrecessionArcSeconds(double t) =>
        (5029.0966 * t) + (1.11113 * t * t) - (0.000006 * t * t * t);
}

/// <summary>The KP lords of a longitude: sign, star (nakshatra), sub and sub-sub.</summary>
public sealed record KpLords(string SignLord, string StarLord, string SubLord, string SubSubLord);

/// <summary>One row of the KP sub-lord table.</summary>
/// <param name="Number">1..249, the KP horary number.</param>
/// <param name="StartArcseconds">Start of the sub, arcseconds of sidereal longitude from 0° Aries.</param>
/// <param name="EndArcseconds">End of the sub (exclusive).</param>
public sealed record KpSubRow(int Number, int StartArcseconds, int EndArcseconds, string SignLord, string StarLord,
    string SubLord);

/// <summary>
/// The Vimshottari subdivision of the zodiac that KP is built on (K. S. Krishnamurti, <i>KP Reader I</i>, the table of
/// 249 sub-lords).
/// </summary>
/// <remarks>
/// Each nakshatra of 13°20′ (48 000″) is divided into nine subs in Vimshottari order starting from its own lord, each
/// in proportion to the lord's dasha years out of 120 - so a sub is <c>years × 400″</c>, an exact integer. A sub that
/// straddles a sign boundary is split into two rows, one per sign lord; that happens six times (at 30°, 90°, 150°,
/// 210°, 270° and 330° - at 60°, 180° and 300° the boundary falls exactly between two subs), giving 243 + 6 = 249.
/// A sub-sub divides a sub the same way, starting from the sub lord.
/// </remarks>
public static class KpSubLordTable
{
    /// <summary>Vimshottari order with dasha years. Ashwini (0) is ruled by Ketu.</summary>
    public static readonly IReadOnlyList<(string Lord, int Years)> Vimshottari =
    [
        ("Ketu", 7), ("Venus", 20), ("Sun", 6), ("Moon", 10), ("Mars", 7), ("Rahu", 18), ("Jupiter", 16),
        ("Saturn", 19), ("Mercury", 17),
    ];

    /// <summary>Sign lords from Aries, the classical (Parashari) rulerships KP uses.</summary>
    public static readonly IReadOnlyList<string> SignLords =
    [
        "Mars", "Venus", "Mercury", "Moon", "Sun", "Mercury", "Venus", "Mars", "Jupiter", "Saturn", "Saturn",
        "Jupiter",
    ];

    public const int NakshatraArcseconds = 48_000;
    private const int ArcsecondsPerYear = NakshatraArcseconds / 120;
    private const int SignArcseconds = 108_000;
    private const int CircleArcseconds = 1_296_000;

    /// <summary>The 249 rows, in zodiac order.</summary>
    public static IReadOnlyList<KpSubRow> Rows { get; } = Build();

    private static KpSubRow[] Build()
    {
        var rows = new List<KpSubRow>(249);
        for (var nakshatra = 0; nakshatra < 27; nakshatra++)
        {
            var start = nakshatra * NakshatraArcseconds;
            var starLord = Vimshottari[nakshatra % 9].Lord;
            for (var step = 0; step < 9; step++)
            {
                var (subLord, years) = Vimshottari[(nakshatra + step) % 9];
                var end = start + (years * ArcsecondsPerYear);
                var boundary = ((start / SignArcseconds) + 1) * SignArcseconds;
                if (boundary < end)
                {
                    rows.Add(Row(rows.Count + 1, start, boundary, starLord, subLord));
                    rows.Add(Row(rows.Count + 1, boundary, end, starLord, subLord));
                }
                else
                {
                    rows.Add(Row(rows.Count + 1, start, end, starLord, subLord));
                }

                start = end;
            }
        }

        return [.. rows];
    }

    private static KpSubRow Row(int number, int start, int end, string starLord, string subLord) =>
        new(number, start, end, SignLords[start / SignArcseconds], starLord, subLord);

    /// <summary>The four lords of a sidereal longitude (KP ayanamsa).</summary>
    public static KpLords LordsOf(double siderealLongitude)
    {
        var longitude = KundaliEngine.Normalize(siderealLongitude);
        var arcseconds = longitude * 3600.0;
        var nakshatra = Math.Min((int)Math.Floor(arcseconds / NakshatraArcseconds), 26);
        var into = arcseconds - (nakshatra * (double)NakshatraArcseconds);

        // Sub: walk the nine Vimshottari spans from the star lord.
        var subIndex = 0;
        var subStart = 0.0;
        for (; subIndex < 8; subIndex++)
        {
            var span = Vimshottari[(nakshatra + subIndex) % 9].Years * (double)ArcsecondsPerYear;
            if (into < subStart + span) break;
            subStart += span;
        }

        var sub = Vimshottari[(nakshatra + subIndex) % 9];

        // Sub-sub: the sub divided the same way, from the sub lord.
        var subSpan = sub.Years * (double)ArcsecondsPerYear;
        var intoSub = into - subStart;
        var firstSubSub = (nakshatra + subIndex) % 9;
        var subSubIndex = 0;
        var subSubStart = 0.0;
        for (; subSubIndex < 8; subSubIndex++)
        {
            var span = subSpan * Vimshottari[(firstSubSub + subSubIndex) % 9].Years / 120.0;
            if (intoSub < subSubStart + span) break;
            subSubStart += span;
        }

        var sign = Math.Min((int)Math.Floor(arcseconds / SignArcseconds), 11);
        return new KpLords(SignLords[sign], Vimshottari[nakshatra % 9].Lord, sub.Lord,
            Vimshottari[(firstSubSub + subSubIndex) % 9].Lord);
    }

    /// <summary>The horary number (1..249) of the sub containing a longitude.</summary>
    public static int SubNumberOf(double siderealLongitude)
    {
        var arcseconds = KundaliEngine.Normalize(siderealLongitude) * 3600.0;
        if (arcseconds >= CircleArcseconds) arcseconds = 0;
        foreach (var row in Rows)
            if (arcseconds < row.EndArcseconds)
                return row.Number;
        return Rows[^1].Number;
    }
}

/// <summary>A planet's KP placement.</summary>
public sealed record KpPlanet(string Planet, double Longitude, bool? Retrograde, KpLords Lords, int House);

/// <summary>A KP cusp.</summary>
public sealed record KpCusp(int House, double Longitude, KpLords Lords);

/// <summary>Four-level KP significators for one house: the planets in the star of an occupant (1), the occupants (2),
/// the planets in the star of the cusp's sign lord (3) and the cusp's sign lord itself (4).</summary>
public sealed record KpHouseSignificators(int House, IReadOnlyList<string> Level1, IReadOnlyList<string> Level2,
    IReadOnlyList<string> Level3, IReadOnlyList<string> Level4);

/// <summary>The houses one planet signifies, by level: houses occupied by its star lord (1), the house it occupies (2),
/// houses owned by its star lord (3), houses it owns (4).</summary>
public sealed record KpPlanetSignificators(string Planet, string StarLord, IReadOnlyList<int> Level1,
    IReadOnlyList<int> Level2, IReadOnlyList<int> Level3, IReadOnlyList<int> Level4);

/// <summary>The whole KP chart.</summary>
public sealed record KpChart(double AyanamsaDegrees, IReadOnlyList<KpCusp> Cusps, IReadOnlyList<KpPlanet> Planets,
    IReadOnlyList<KpHouseSignificators> HouseSignificators,
    IReadOnlyList<KpPlanetSignificators> PlanetSignificators);

/// <summary>
/// KP chart assembly: planets and Placidus cusps under the KP ayanamsa, house occupancy by cusp (a planet belongs to
/// the bhava whose cusp it has passed and whose next cusp it has not), and the four-level significators of
/// K. S. Krishnamurti, <i>KP Reader</i> (the order of strength: occupant's star, occupant, owner's star, owner).
/// </summary>
/// <remarks>Rahu and Ketu enter the tables as occupants and as star lords. They own no sign, so they never appear at
/// level 4; KP's "nodes as agents" rule (a node also signifies what its sign lord and conjoined planets do) is an
/// interpretive refinement and is not folded into these levels.</remarks>
public static class KpChartBuilder
{
    /// <summary>Builds the chart. Longitudes are sidereal under the KP ayanamsa.</summary>
    public static KpChart Build(double ayanamsaDegrees, IReadOnlyList<double> cuspLongitudes,
        IReadOnlyList<(string Planet, double Longitude, bool? Retrograde)> planets)
    {
        ArgumentNullException.ThrowIfNull(cuspLongitudes);
        ArgumentNullException.ThrowIfNull(planets);
        if (cuspLongitudes.Count != 12)
            throw new ArgumentException("Exactly twelve cusps are required.", nameof(cuspLongitudes));

        var cusps = cuspLongitudes
            .Select((longitude, index) => new KpCusp(index + 1, longitude, KpSubLordTable.LordsOf(longitude)))
            .ToArray();
        var placed = planets
            .Select(planet => new KpPlanet(planet.Planet, planet.Longitude, planet.Retrograde,
                KpSubLordTable.LordsOf(planet.Longitude), HouseOf(planet.Longitude, cuspLongitudes)))
            .ToArray();

        var houseOf = placed.ToDictionary(planet => planet.Planet, planet => planet.House, StringComparer.Ordinal);
        var starOf = placed.ToDictionary(planet => planet.Planet, planet => planet.Lords.StarLord,
            StringComparer.Ordinal);
        var owned = cusps.ToDictionary(cusp => cusp.House, cusp => cusp.Lords.SignLord);

        IReadOnlyList<string> InStarOf(IEnumerable<string> lords)
        {
            var set = lords.ToHashSet(StringComparer.Ordinal);
            return placed.Where(planet => set.Contains(planet.Lords.StarLord)).Select(planet => planet.Planet)
                .ToArray();
        }

        var houses = cusps.Select(cusp =>
        {
            var occupants = placed.Where(planet => planet.House == cusp.House).Select(planet => planet.Planet)
                .ToArray();
            var owner = cusp.Lords.SignLord;
            return new KpHouseSignificators(cusp.House, InStarOf(occupants), occupants, InStarOf([owner]), [owner]);
        }).ToArray();

        // A planet owns the houses whose cusp falls in a sign it rules (KP counts ownership by cusp, not by bhava).
        IReadOnlyList<int> OwnedBy(string planet) =>
            owned.Where(pair => pair.Value == planet).Select(pair => pair.Key).Order().ToArray();

        var planetSignificators = placed.Select(planet =>
        {
            var star = starOf[planet.Planet];
            IReadOnlyList<int> starHouse = houseOf.TryGetValue(star, out var house) ? [house] : [];
            return new KpPlanetSignificators(planet.Planet, star, starHouse, [planet.House], OwnedBy(star),
                OwnedBy(planet.Planet));
        }).ToArray();

        return new KpChart(ayanamsaDegrees, cusps, placed, houses, planetSignificators);
    }

    /// <summary>The bhava (1..12) of a longitude: the house whose cusp it has reached and whose next cusp it has not.</summary>
    public static int HouseOf(double longitude, IReadOnlyList<double> cusps)
    {
        ArgumentNullException.ThrowIfNull(cusps);
        for (var house = 0; house < 12; house++)
        {
            var start = cusps[house];
            var width = KundaliEngine.Normalize(cusps[(house + 1) % 12] - start);
            if (KundaliEngine.Normalize(longitude - start) < width)
                return house + 1;
        }

        return 1;
    }
}

/// <summary>KP ruling planets (K. S. Krishnamurti, <i>KP Reader VI</i>, Horary): the lords of the ascendant (sign,
/// star, sub), of the Moon (sign, star, sub) and of the day.</summary>
public static class KpRulingPlanetsCalculator
{
    /// <summary>Weekday lords, Sunday first.</summary>
    public static readonly IReadOnlyList<string> WeekdayLords =
        ["Sun", "Moon", "Mars", "Mercury", "Jupiter", "Venus", "Saturn"];

    /// <summary>The ruling planets once each, in the conventional order: ascendant sign, star and sub lords; Moon
    /// sign, star and sub lords; day lord. A missing part (no ascendant, no day lord) is skipped.</summary>
    public static IReadOnlyList<string> Ordered(KpLords? ascendant, KpLords moon, string? dayLord)
    {
        var ordered = new List<string>();
        void Add(string? planet)
        {
            if (planet is not null && !ordered.Contains(planet)) ordered.Add(planet);
        }

        Add(ascendant?.SignLord);
        Add(ascendant?.StarLord);
        Add(ascendant?.SubLord);
        Add(moon.SignLord);
        Add(moon.StarLord);
        Add(moon.SubLord);
        Add(dayLord);
        return ordered;
    }
}
