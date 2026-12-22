using System.Globalization;
using Coordinates = MyVedicStar.Astronomy.Coordinates;

namespace MyVedicStar.Kundali.Calculation;

/// <summary>One named sub-part of a Shadbala component, in virupas, so the basis of every total can be audited.</summary>
internal readonly record struct ShadbalaPart(string Name, double Virupas);

/// <summary>
/// Sthana Bala (positional strength), BPHS ch. 27 v. 1-6: Uchcha + Saptavargaja + Ojayugma + Kendradi + Drekkana.
/// </summary>
internal static class ShadbalaSthana
{
    /// <summary>The seven vargas of Saptavargaja Bala (BPHS 27.2-4): D1, D2, D3, D7, D9, D12, D30.</summary>
    private static readonly int[] SaptaVargas = [1, 2, 3, 7, 9, 12, 30];

    /// <summary>
    /// Saptavargaja values by compound relationship, B.V. Raman's table ("Graha and Bhava Balas"): moolatrikona 45
    /// (rasi only), own 30, great friend 22.5, friend 15, neutral 7.5, enemy 3.75, great enemy 1.875 virupas.
    /// </summary>
    /// <remarks>Santhanam's BPHS rendering gives 20/10/4/2 for the last four. Raman's halving series is used because it
    /// is the one his worked example (and V.P. Jain's) is computed with; the two published examples reproduce only
    /// under it. Index is compound score + 2.</remarks>
    private static readonly double[] CompoundRelationVirupas = [1.875, 3.75, 7.5, 15.0, 22.5];

    public static IReadOnlyList<ShadbalaPart> Parts(string planet, IReadOnlyDictionary<string, double> longitudes,
        double? ascendant)
    {
        var longitude = longitudes[planet];
        var parts = new List<ShadbalaPart>(5)
        {
            new("Uchcha", PlanetaryDignity.AngularSeparation(longitude, DebilitationDegree(planet)) / 3.0),
            new("Saptavargaja", Saptavargaja(planet, longitudes)),
            new("Ojayugma", Ojayugma(planet, longitude)),
        };

        if (ascendant is { } lagna)
            parts.Add(new ShadbalaPart(Shadbala.SubParts.Kendradi, Kendradi(longitude, lagna)));

        parts.Add(new ShadbalaPart("Drekkana", Drekkana(planet, longitude)));
        return parts;
    }

    /// <summary>Deep debilitation point per planet (180 degrees from deep exaltation), sidereal degrees.</summary>
    public static double DebilitationDegree(string planet) => planet switch
    {
        "Sun" => 190.0,
        "Moon" => 213.0,
        "Mars" => 118.0,
        "Mercury" => 345.0,
        "Jupiter" => 275.0,
        "Venus" => 177.0,
        "Saturn" => 20.0,
        _ => throw new ArgumentException($"'{planet}' is not a scored Shadbala planet.", nameof(planet))
    };

    /// <summary>
    /// Sum over the seven vargas of the planet's dignity in the varga sign: moolatrikona (rasi only), own sign, else
    /// its compound (natural + temporal) relationship with the sign's lord.
    /// </summary>
    private static double Saptavargaja(string planet, IReadOnlyDictionary<string, double> longitudes)
    {
        var longitude = longitudes[planet];
        var total = 0.0;
        foreach (var varga in SaptaVargas)
        {
            var sign = DivisionalCharts.SignIn(varga, longitude);
            if (varga == 1 && PlanetaryDignity.IsInMoolatrikona(planet, longitude))
                total += 45.0;
            else if (PlanetaryDignity.OwnsSign(planet, sign))
                total += 30.0;
            else
                total += CompoundRelationVirupas[CompoundRelationship(planet, PlanetaryDignity.SignRuler(sign),
                    longitudes) + 2];
        }

        return total;
    }

    /// <summary>
    /// Panchadha (compound) relationship, -2..+2: natural relationship plus temporal - the lord is a temporary friend
    /// when it occupies the 2nd, 3rd, 4th, 10th, 11th or 12th sign from the planet in the rasi chart, an enemy otherwise.
    /// </summary>
    private static int CompoundRelationship(string planet, string lord, IReadOnlyDictionary<string, double> longitudes)
    {
        var offset = (KundaliEngine.SignOf(longitudes[lord]) - KundaliEngine.SignOf(longitudes[planet]) + 12) % 12 + 1;
        var temporal = offset is 2 or 3 or 4 or 10 or 11 or 12 ? 1 : -1;
        return PlanetaryDignity.NaturalRelationship(planet, lord) + temporal;
    }

    /// <summary>Ojayugma (BPHS 27.4.5): Moon and Venus gain 15 in an even rasi and 15 in an even navamsa; the others
    /// in odd ones.</summary>
    private static double Ojayugma(string planet, double longitude)
    {
        var prefersEven = planet is "Moon" or "Venus";
        var virupas = 0.0;
        foreach (var sign in new[] { KundaliEngine.SignOf(longitude), DivisionalCharts.SignIn(9, longitude) })
        {
            var even = sign % 2 == 1;
            if (even == prefersEven)
                virupas += 15.0;
        }

        return virupas;
    }

    /// <summary>Kendradi (BPHS 27.5): 60 in a kendra, 30 in a panaphara, 15 in an apoklima, counted by whole sign from
    /// the ascendant's sign - the owner-approved house system.</summary>
    private static double Kendradi(double longitude, double ascendant)
    {
        var house = (KundaliEngine.SignOf(longitude) - KundaliEngine.SignOf(ascendant) + 12) % 12 + 1;
        return (house % 3) switch
        {
            1 => 60.0,
            2 => 30.0,
            _ => 15.0
        };
    }

    /// <summary>Drekkana (BPHS 27.6): male planets (Sun, Mars, Jupiter) gain 15 in the first decanate, neuter
    /// (Mercury, Saturn) in the second, female (Moon, Venus) in the third.</summary>
    private static double Drekkana(string planet, double longitude)
    {
        var decanate = (int)(KundaliEngine.Normalize(longitude) % 30.0 / 10.0);
        var favoured = planet switch
        {
            "Sun" or "Mars" or "Jupiter" => 0,
            "Mercury" or "Saturn" => 1,
            _ => 2
        };
        return decanate == favoured ? 15.0 : 0.0;
    }
}

/// <summary>
/// House cusps for Dig Bala and Bhava Bala. Equal houses from the ascendant degree by default; Sripati when a midheaven
/// is supplied (see <see cref="ShadbalaChart.MidheavenLongitude"/>).
/// </summary>
internal static class ShadbalaHouses
{
    /// <summary>Bhava madhya (mid-point) longitudes of houses 1-12, index 0 = house 1.</summary>
    public static double[] Madhyas(double ascendant, double? midheaven)
    {
        if (midheaven is not { } mc)
            return Enumerable.Range(0, 12).Select(house => KundaliEngine.Normalize(ascendant + (30.0 * house)))
                .ToArray();

        // Sripati: the four angles are the 1st, 4th, 7th and 10th madhyas; each quadrant is trisected.
        var ic = KundaliEngine.Normalize(mc + 180.0);
        var angles = new[] { ascendant, ic, KundaliEngine.Normalize(ascendant + 180.0), mc };
        var madhyas = new double[12];
        for (var quadrant = 0; quadrant < 4; quadrant++)
        {
            var start = angles[quadrant];
            var span = KundaliEngine.Normalize(angles[(quadrant + 1) % 4] - start);
            for (var step = 0; step < 3; step++)
                madhyas[(quadrant * 3) + step] = KundaliEngine.Normalize(start + (span * step / 3.0));
        }

        return madhyas;
    }
}

/// <summary>
/// Dig Bala (directional strength), BPHS 27.7: the distance of the planet from its powerless point, divided by 3.
/// </summary>
internal static class ShadbalaDig
{
    /// <summary>House whose madhya is the powerless point: the 4th for the Sun and Mars, the 7th for Jupiter and
    /// Mercury, the 10th for the Moon and Venus, the 1st for Saturn.</summary>
    private static int PowerlessHouse(string planet) => planet switch
    {
        "Sun" or "Mars" => 4,
        "Jupiter" or "Mercury" => 7,
        "Moon" or "Venus" => 10,
        "Saturn" => 1,
        _ => throw new ArgumentException($"'{planet}' is not a scored Shadbala planet.", nameof(planet))
    };

    public static double Virupas(string planet, double longitude, double[] madhyas) =>
        PlanetaryDignity.AngularSeparation(longitude, madhyas[PowerlessHouse(planet) - 1]) / 3.0;
}

/// <summary>
/// Kala Bala (temporal strength), BPHS 27.8-17 and 20: Natonnata, Paksha, Tribhaga, Abda/Masa/Vara/Hora, Ayana, with
/// Yuddha handled by the caller.
/// </summary>
internal static class ShadbalaKala
{
    /// <summary>Days elapsed from Creation to 1 January 1860 (BPHS 27.13, Santhanam), the ahargana base.</summary>
    private const long AharganaAt1860 = 714_404_108_573L;

    /// <summary>1 January 1860 as a day number, for counting days onward from the base.</summary>
    private static readonly int Base1860DayNumber = new DateOnly(1860, 1, 1).DayNumber;

    /// <summary>Weekday lords from remainder 0 (Saturday) - BPHS 27.13's "remainder 1 = Sunday".</summary>
    private static readonly string[] WeekdayLordByRemainder =
        ["Saturn", "Sun", "Moon", "Mars", "Mercury", "Jupiter", "Venus"];

    /// <summary>Weekday lord from a System.DayOfWeek.</summary>
    private static readonly string[] WeekdayLord = ["Sun", "Moon", "Mars", "Mercury", "Jupiter", "Venus", "Saturn"];

    /// <summary>The descending Chaldean order the planetary hours follow: each hora's lord is the 6th weekday lord
    /// from the previous one (BPHS 27.13).</summary>
    private static readonly string[] HoraOrder = ["Sun", "Venus", "Mercury", "Moon", "Saturn", "Jupiter", "Mars"];

    /// <summary>
    /// Maximum declination used for Kranti and the Ayana formula. Raman (and the Surya Siddhanta) use 24 degrees; his
    /// worked example reproduces only with it. BPHS-Santhanam prints 23 deg 27'; the difference is at most ~0.7
    /// virupa.
    /// </summary>
    public const double ParamaKrantiDegrees = 24.0;

    public static IReadOnlyList<ShadbalaPart> Parts(string planet, IReadOnlyDictionary<string, double> longitudes,
        ShadbalaMoment moment, ShadbalaDay day) =>
    [
        new("Natonnata", Natonnata(planet, moment.SunHourAngleDegrees)),
        new("Paksha", Paksha(planet, longitudes)),
        new("Tribhaga", Tribhaga(planet, moment.JulianDayUt, day)),
        new("Abda", AbdaLord(day.CivilDate) == planet ? 15.0 : 0.0),
        new("Masa", MasaLord(day.CivilDate) == planet ? 30.0 : 0.0),
        new("Vara", VaraLord(day.CivilDate) == planet ? 45.0 : 0.0),
        new("Hora", HoraLord(moment.JulianDayUt, day) == planet ? 60.0 : 0.0),
        new("Ayana", Ayana(planet, longitudes[planet] + moment.AyanamsaDegrees)),
    ];

    /// <summary>
    /// Natonnata (Divaratri) Bala, BPHS 27.8-9. Unnata is the time from apparent midnight; the Sun, Jupiter and Venus
    /// take twice the unnata in ghatis (60 at noon), the Moon, Mars and Saturn the complement (60 at midnight), Mercury
    /// always 60. Measured from the Sun's apparent hour angle: 180 degrees = 30 ghatis.
    /// </summary>
    public static double Natonnata(string planet, double sunHourAngle)
    {
        var dayStrength = (180.0 - Math.Abs(sunHourAngle)) / 3.0;
        return planet switch
        {
            "Mercury" => 60.0,
            "Sun" or "Jupiter" or "Venus" => dayStrength,
            _ => 60.0 - dayStrength
        };
    }

    /// <summary>
    /// Paksha Bala, BPHS 27.10-11: the Moon-Sun elongation (folded to 0-180) divided by 3 for benefics, 60 minus that
    /// for malefics. The Moon's own Paksha Bala always uses the benefic form - it measures her light - and it is counted
    /// a second time as her Chesta Bala (BPHS 27.18), which is Raman's "Moon's Paksha Bala doubled".
    /// </summary>
    public static double Paksha(string planet, IReadOnlyDictionary<string, double> longitudes)
    {
        var elongation = PlanetaryDignity.AngularSeparation(longitudes["Moon"], longitudes["Sun"]);
        var benefic = elongation / 3.0;
        return planet == "Moon" || ShadbalaDrishti.IsBenefic(planet, longitudes) ? benefic : 60.0 - benefic;
    }

    /// <summary>
    /// Tribhaga Bala, BPHS 27.12: Mercury, the Sun and Saturn own the three thirds of the day, the Moon, Venus and Mars
    /// those of the night, 60 virupas each; Jupiter always receives 60.
    /// </summary>
    public static double Tribhaga(string planet, double julianDayUt, ShadbalaDay day)
    {
        if (planet == "Jupiter")
            return 60.0;

        var isDay = julianDayUt < day.SunsetJulianDayUt;
        var start = isDay ? day.SunriseJulianDayUt : day.SunsetJulianDayUt;
        var end = isDay ? day.SunsetJulianDayUt : day.NextSunriseJulianDayUt;
        var third = Math.Clamp((int)(3.0 * (julianDayUt - start) / (end - start)), 0, 2);
        string[] owners = isDay ? ["Mercury", "Sun", "Saturn"] : ["Moon", "Venus", "Mars"];
        return owners[third] == planet ? 60.0 : 0.0;
    }

    /// <summary>Days from Creation to the Vedic day (BPHS 27.13).</summary>
    public static long Ahargana(DateOnly civilDate) => AharganaAt1860 + (civilDate.DayNumber - Base1860DayNumber);

    /// <summary>Lord of the (360-day) year: (3 x floor(A/360) + 1) mod 7, remainder 1 = Sunday (BPHS 27.13).</summary>
    public static string AbdaLord(DateOnly civilDate) =>
        WeekdayLordByRemainder[(int)(((Ahargana(civilDate) / 360 * 3) + 1) % 7)];

    /// <summary>Lord of the (30-day) month: (2 x floor(A/30) + 1) mod 7 (BPHS 27.13).</summary>
    public static string MasaLord(DateOnly civilDate) =>
        WeekdayLordByRemainder[(int)(((Ahargana(civilDate) / 30 * 2) + 1) % 7)];

    /// <summary>Lord of the weekday of the Vedic day: A mod 7 (BPHS 27.13). Equal to the civil weekday's lord, which
    /// a test pins so the ahargana base cannot drift.</summary>
    public static string VaraLord(DateOnly civilDate) => WeekdayLordByRemainder[(int)(Ahargana(civilDate) % 7)];

    /// <summary>The civil weekday's lord, used to cross-check <see cref="VaraLord"/>.</summary>
    public static string CivilWeekdayLord(DateOnly civilDate) => WeekdayLord[(int)civilDate.DayOfWeek];

    /// <summary>
    /// Lord of the planetary hour at birth: horas of one hour (2.5 ghatis) counted from sunrise, the first ruled by the
    /// day's lord, each next by the 6th lord from the last (BPHS 27.13; Raman's convention of 60-minute horas).
    /// </summary>
    public static string HoraLord(double julianDayUt, ShadbalaDay day)
    {
        var hours = (int)Math.Floor((julianDayUt - day.SunriseJulianDayUt) * 24.0);
        var first = Array.IndexOf(HoraOrder, VaraLord(day.CivilDate));
        return HoraOrder[(first + hours) % 7];
    }

    /// <summary>
    /// Ayana Bala, BPHS 27.15-17: (24 + Kranti) x 60/48 virupas, where Kranti is the declination of the planet's
    /// sayana longitude (ecliptic point, maximum 24 degrees). North declination adds for the Sun, Mars, Jupiter and
    /// Venus, south declination adds for the Moon and Saturn, and Mercury's always adds. The Sun's Ayana Bala is
    /// "doubled" (27.17): the second copy is his Chesta Bala (27.18), so it is not doubled here.
    /// </summary>
    public static double Ayana(string planet, double sayanaLongitude)
    {
        var kranti = Math.Asin(Math.Sin(ToRadians(ParamaKrantiDegrees)) * Math.Sin(ToRadians(sayanaLongitude)))
                     * (180.0 / Math.PI);
        var signed = planet switch
        {
            "Moon" or "Saturn" => -kranti,
            "Mercury" => Math.Abs(kranti),
            _ => kranti
        };
        return (ParamaKrantiDegrees + signed) * 60.0 / (2.0 * ParamaKrantiDegrees);
    }

    private static double ToRadians(double degrees) => degrees * (Math.PI / 180.0);
}

/// <summary>
/// Chesta Bala (motional strength), BPHS 27.24-25 with 27.18 for the luminaries.
/// </summary>
/// <remarks>
/// <para>For Mars to Saturn the classical Seeghra-kendra method: Chesta kendra = seeghrocha - (mean + true)/2, reduced
/// to 0-180 degrees, divided by 3. For the superior planets the madhya (mean) is the planet's mean longitude and the
/// seeghrocha the mean Sun; for Mercury and Venus the madhya is the mean Sun and the seeghrocha the planet's mean
/// heliocentric longitude. A retrograde planet near opposition (or inferior conjunction) scores near 60.</para>
/// <para><b>Mean longitudes.</b> Meeus, Astronomical Algorithms (2nd ed.), Table 31.A - mean longitudes referred to the
/// mean equinox of date - rather than the Surya Siddhanta mean motions with bija corrections Raman's tables use. The
/// ayanamsa cancels in the kendra (every term is a longitude in the same frame). The difference from Raman's tables is
/// the main residual against his worked example and is quantified by the validation tests.</para>
/// </remarks>
internal static class ShadbalaChesta
{
    /// <summary>Meeus Table 31.A, mean longitude L (mean equinox of date) as a0 + a1 T + a2 T^2 + a3 T^3, degrees.</summary>
    private static readonly IReadOnlyDictionary<string, double[]> MeanLongitudeSeries =
        new Dictionary<string, double[]>(StringComparer.Ordinal)
        {
            ["Mercury"] = [252.250906, 149474.0722491, 0.00030350, 0.000000018],
            ["Venus"] = [181.979801, 58519.2130302, 0.00031014, 0.000000015],
            ["Earth"] = [100.466457, 36000.7698278, 0.00030322, 0.000000020],
            ["Mars"] = [355.433000, 19141.6964471, 0.00031052, 0.000000016],
            ["Jupiter"] = [34.351519, 3036.3027748, 0.00022330, 0.000000037],
            ["Saturn"] = [50.077444, 1223.5110686, 0.00051908, -0.000000030],
        };

    /// <summary>Chesta Bala of Mars, Mercury, Jupiter, Venus or Saturn, with its kendra for the basis.</summary>
    public static (double Virupas, double Kendra) ForStarPlanet(string planet, double trueSayanaLongitude,
        double julianDayUt)
    {
        var centuries = (Coordinates.TimeScales.UtToTt(julianDayUt) - 2451545.0) / 36525.0;
        var meanSun = KundaliEngine.Normalize(MeanLongitude("Earth", centuries) + 180.0);
        var meanPlanet = MeanLongitude(planet, centuries);
        var inferior = planet is "Mercury" or "Venus";

        var madhya = inferior ? meanSun : meanPlanet;
        var seeghrocha = inferior ? meanPlanet : meanSun;

        // Average of mean and true taken the short way round the circle, so a pair straddling 0 degrees averages near
        // 0 and not near 180.
        var average = madhya + (Normalize180(trueSayanaLongitude - madhya) / 2.0);
        var kendra = PlanetaryDignity.AngularSeparation(seeghrocha, average);
        return (kendra / 3.0, kendra);
    }

    /// <summary>Mean longitude of a planet (or of the Earth) from Meeus Table 31.A.</summary>
    internal static double MeanLongitude(string body, double centuries)
    {
        var a = MeanLongitudeSeries[body];
        return KundaliEngine.Normalize(a[0] + (centuries * (a[1] + (centuries * (a[2] + (centuries * a[3]))))));
    }

    private static double Normalize180(double degrees)
    {
        var wrapped = KundaliEngine.Normalize(degrees);
        return wrapped > 180.0 ? wrapped - 360.0 : wrapped;
    }
}

/// <summary>Formatting for basis strings: invariant, three decimals, so a basis never depends on the host culture.</summary>
internal static class ShadbalaFormat
{
    public static string Of(double value) => value.ToString("0.###", CultureInfo.InvariantCulture);

    public static string Of(IEnumerable<ShadbalaPart> parts) =>
        string.Join(" + ", parts.Select(part => $"{part.Name.ToLowerInvariant()} {Of(part.Virupas)}"));
}
