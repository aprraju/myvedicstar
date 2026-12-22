using Microsoft.Extensions.DependencyInjection;
using MyVedicStar.Astronomy.Calculation;
using MyVedicStar.Kundali.Calculation;
using MyVedicStar.VedicProfiles.Shared;
using Coordinates = MyVedicStar.Astronomy.Coordinates;

namespace MyVedicStar.Kundali.Tests.Unit;

/// <summary>
/// Shadbala against two published worked examples, component by component.
/// </summary>
/// <remarks>
/// <para><b>Sources.</b> (1) B.V. Raman, "Graha and Bhava Balas", the standard horoscope: 16 October 1918, 14:22:16
/// IST, 13°N 77°35'E, with the book's own sidereal (Raman ayanamsa) longitudes. (2) V.P. Jain, "A Text Book for
/// Shadbala" example: 13 September 1981, 01:30 IST, 28°39'N 77°13'E (Delhi), Lahiri. The expected figures are the
/// books' as transcribed in the PyJHora test-suite (<c>shadbala_BVRamanBook_tests</c>,
/// <c>shadbala_VPJainBook_tests</c>), in virupas.</para>
/// <para><b>House frame.</b> Both books measure Dig Bala from Sripati bhava madhyas (the midheaven is the 10th). The
/// production default is equal houses from the ascendant degree (the owner's whole-sign frame); to test the RULE
/// against the books, these tests pass the midheaven - computed here from the astronomy package's sidereal time - so
/// the rule runs under the books' own convention. <see cref="Production_dig_differs_from_the_books_only_by_the_house_frame"/>
/// bounds what the production frame changes.</para>
/// <para><b>Known, explained residuals</b> (each tolerance below states which applies):</para>
/// <list type="bullet">
/// <item>Natonnata: the books time the birth from local mean midnight; this engine uses the Sun's apparent hour angle
/// (BPHS 27.8, "apparent birth time") - up to ~0.3 virupa.</item>
/// <item>Ayana: the books read Kranti from tables (rounded to the minute) - up to ~0.6 virupa.</item>
/// <item>Chesta of the star planets: the books take mean longitudes from Surya Siddhanta tables with bija corrections;
/// this engine uses Meeus Table 31.A. Within 1.2 virupas for Mars, Jupiter, Venus and Saturn; Mercury, whose
/// seeghrocha moves 4 degrees a day, differs by up to 5 virupas in both books.</item>
/// <item>Raman's Mars Dig Bala (64.30) exceeds the 60-virupa maximum: the book did not reduce an arc above 180
/// degrees, which BPHS 27.7 requires. The engine folds it, and the test asserts the folded value.</item>
/// <item>V.P. Jain treats moolatrikona by whole sign, and his Mars sits 0.25 degree earlier (across a navamsa
/// boundary) than this ephemeris places it, so his Saptavargaja for the Sun, Mars and Mercury is not compared; the
/// four others are, exactly.</item>
/// </list>
/// <para>Both books fold the Sun's second Ayana Bala and the Moon's second Paksha Bala into Kala and print Chesta 0
/// for the luminaries; this engine reports the second copy as Chesta (BPHS 27.18), so Kala + Chesta is compared for
/// them. Totals are identical either way.</para>
/// </remarks>
public sealed class ShadbalaPublishedExampleTests
{
    private static readonly string[] Planets = ["Sun", "Moon", "Mars", "Mercury", "Jupiter", "Venus", "Saturn"];

    // ---- B.V. Raman, Graha and Bhava Balas (book values, virupas) -------------------------------------------------
    private static readonly double[] RamanSthana = [198, 126.5, 172.06, 279.5, 157.58, 178.2, 177.3];
    private static readonly double[] RamanSaptavargaja = [90, 48.75, 90, 135, 71.25, 116.25, 97.5];
    private static readonly double[] RamanOjayugma = [30, 15, 15, 30, 15, 30, 15];
    private static readonly double[] RamanKendradi = [60, 30, 30, 60, 15, 15, 30];
    private static readonly double[] RamanDrekkana = [15, 0, 0, 0, 0, 15, 0];
    private static readonly double[] RamanDig = [48.10, 31.56, 64.30, 21.09, 11.50, 15.15, 58.02];
    private static readonly double[] RamanNatonnata = [48.32, 11.68, 11.68, 60, 48.32, 48.32, 11.68];
    private static readonly double[] RamanPaksha = [16.54, 86.92, 16.54, 16.54, 43.46, 43.46, 16.54];
    private static readonly double[] RamanTribhaga = [0, 0, 0, 0, 60, 0, 60];
    private static readonly double[] RamanAbda = [0, 0, 0, 0, 0, 0, 15];
    private static readonly double[] RamanMasa = [0, 0, 0, 30, 0, 0, 0];
    private static readonly double[] RamanVara = [0, 0, 0, 45, 0, 0, 0];
    private static readonly double[] RamanHora = [0, 60, 0, 0, 0, 0, 0];
    private static readonly double[] RamanAyana = [38.12, 43.44, 1.84, 41.25, 59.4, 23.75, 13.75];
    private static readonly double[] RamanKala = [102.98, 202.04, 30.06, 192.79, 211.18, 115.53, 116.97];
    private static readonly double[] RamanChesta = [0, 0, 22.23, 2.3, 35.26, 5.95, 21.14];
    private static readonly double[] RamanNaisargika = [60.0, 51.43, 17.14, 25.70, 34.28, 42.85, 8.57];
    private static readonly double[] RamanDrik = [15.86, -21.73, 0.95, 15.64, -16.04, 18.47, 7.21];
    private static readonly double[] RamanTotal = [424.24, 389.80, 306.20, 537.02, 433.71, 376.15, 389.21];

    // ---- V.P. Jain, A Text Book for Shadbala (book values, virupas) -----------------------------------------------
    private static readonly double[] JainUchcha = [14.54, 32.17, 4.94, 58.16, 34.85, 3.09, 48.81];
    private static readonly double[] JainSaptavargaja = [127.5, 30, 135, 120, 58.13, 150, 82.5];
    private static readonly double[] JainDig = [6.59, 12.22, 20.99, 31.97, 31.99, 53.29, 26.67];
    private static readonly double[] JainNatonnata = [6.1, 53.9, 53.9, 60.0, 6.1, 6.1, 53.9];
    private static readonly double[] JainPaksha = [5.62, 108.76, 5.62, 54.38, 54.38, 54.38, 5.62];
    private static readonly double[] JainTribhaga = [0, 0, 0, 0, 60, 60, 0];
    private static readonly double[] JainAbda = [0, 0, 15, 0, 0, 0, 0];
    private static readonly double[] JainMasa = [0, 0, 30, 0, 0, 0, 0];
    private static readonly double[] JainVara = [0, 0, 0, 0, 0, 0, 45];
    private static readonly double[] JainHora = [0, 0, 0, 60, 0, 0, 0];
    private static readonly double[] JainAyana = [70.08, 43.19, 53.56, 37.10, 22.94, 15.41, 35.04];
    private static readonly double[] JainYuddha = [0, 0, 0, -0.80, 0.80, 0, 0];
    private static readonly double[] JainKala = [81.80, 205.85, 158.08, 210.68, 144.22, 135.89, 139.56];
    private static readonly double[] JainChesta = [0, 0, 20.93, 28.76, 8.43, 28.18, 5.05];
    private static readonly double[] JainDrik = [11.24, -0.32, -5.10, 4.29, 4.32, -2.86, 5.82];

    private static readonly Lazy<ServiceProvider> Astronomy =
        new(() => new ServiceCollection().AddAstronomy().BuildServiceProvider());

    /// <summary>Raman's chart from the book's own longitudes, under Sripati cusps.</summary>
    internal static ShadbalaChart RamanChart(bool sripati = true)
    {
        var longitudes = new Dictionary<string, double>(StringComparer.Ordinal)
        {
            ["Sun"] = Dms(180, 53, 55), ["Moon"] = Dms(311, 17, 19), ["Mars"] = Dms(229, 30, 34),
            ["Mercury"] = Dms(181, 31, 34), ["Jupiter"] = Dms(84, 0, 49), ["Venus"] = Dms(171, 9, 56),
            ["Saturn"] = Dms(124, 22, 41),
        };

        // 14:22:16 IST is 08:52:16 UT; given as UTC so the 1918 tzdb offset for Kolkata (+05:53:20) cannot intervene.
        var moment = Moment(new DateOnly(1918, 10, 16), new TimeOnly(8, 52, 16), "UTC", 13m, 77m + (35m / 60m));

        // The book's ayanamsa is recovered from its own Sun, so sayana longitudes are the book's.
        var ayanamsa = KundaliEngine.Normalize(
            Astronomy.Value.GetRequiredService<IEphemeris>().GetSunLongitude(moment.JulianDayUt) - longitudes["Sun"]);
        moment = moment with { AyanamsaDegrees = ayanamsa };
        var longitude = 77.0 + (35.0 / 60.0);
        var ascendant = KundaliEngine.Normalize(
            AscendantCalculator.TropicalLongitude(moment.JulianDayUt, 13.0, longitude) - ayanamsa);
        return new ShadbalaChart(longitudes, ascendant, moment,
            MidheavenLongitude: sripati ? Midheaven(moment.JulianDayUt, longitude, ayanamsa) : null);
    }

    /// <summary>V.P. Jain's chart, cast end to end by this engine's own astronomy (Lahiri).</summary>
    internal static ShadbalaChart JainChart(bool sripati = true)
    {
        var latitude = 28m + (39m / 60m);
        var longitude = 77m + (13m / 60m);
        var moment = Moment(new DateOnly(1981, 9, 13), new TimeOnly(1, 30), "Asia/Kolkata", latitude, longitude);
        var longitudes = Astronomy.Value.GetRequiredService<IGrahaPositionsProvider>()
            .GetSiderealPositions(moment.JulianDayUt, moment.AyanamsaDegrees)
            .Where(graha => Planets.Contains(graha.Graha.ToString()))
            .ToDictionary(graha => graha.Graha.ToString(), graha => graha.SiderealLongitude!.Value,
                StringComparer.Ordinal);
        var ascendant = KundaliEngine.Normalize(AscendantCalculator.TropicalLongitude(moment.JulianDayUt,
            (double)latitude, (double)longitude) - moment.AyanamsaDegrees);
        return new ShadbalaChart(longitudes, ascendant, moment, MidheavenLongitude: sripati
            ? Midheaven(moment.JulianDayUt, (double)longitude, moment.AyanamsaDegrees)
            : null);
    }

    [Fact]
    public void Raman_sthana_bala_reproduces_the_book()
    {
        var chart = RamanChart();
        for (var i = 0; i < Planets.Length; i++)
        {
            var parts = Parts(ShadbalaSthana.Parts(Planets[i], chart.LongitudeByPlanet, chart.AscendantLongitude));
            Assert.Equal(RamanSaptavargaja[i], parts["Saptavargaja"], 3);
            Assert.Equal(RamanOjayugma[i], parts["Ojayugma"], 3);
            Assert.Equal(RamanKendradi[i], parts["Kendradi"], 3);
            Assert.Equal(RamanDrekkana[i], parts["Drekkana"], 3);
        }

        // Sthana within 0.15 virupa (Uchcha from the book's arc-second longitudes; the book rounds to 0.01).
        AssertComponent(chart, "Sthana", RamanSthana, 0.15);
    }

    [Fact]
    public void Raman_dig_bala_reproduces_the_book_and_folds_the_arc_the_book_left_unreduced()
    {
        var chart = RamanChart();
        var expected = RamanDig.ToArray();
        // Mars: 64.30 virupas is an unreduced 192.9-degree arc / 3; BPHS 27.7 reduces it to 360 - 192.9 first.
        expected[2] = (360.0 - (3.0 * RamanDig[2])) / 3.0;
        AssertComponent(chart, "Dig", expected, 0.4);
    }

    [Fact]
    public void Raman_kala_bala_parts_reproduce_the_book()
    {
        var chart = RamanChart();
        var day = chart.Moment!.Day!;
        for (var i = 0; i < Planets.Length; i++)
        {
            var parts = Parts(ShadbalaKala.Parts(Planets[i], chart.LongitudeByPlanet, chart.Moment, day));
            Assert.InRange(parts["Natonnata"], RamanNatonnata[i] - 0.35, RamanNatonnata[i] + 0.35);
            // The Moon's book Paksha is doubled (Kala + her Chesta).
            Assert.InRange(parts["Paksha"] * (Planets[i] == "Moon" ? 2 : 1), RamanPaksha[i] - 0.05,
                RamanPaksha[i] + 0.05);
            Assert.Equal(RamanTribhaga[i], parts["Tribhaga"]);
            Assert.Equal(RamanAbda[i], parts["Abda"]);
            Assert.Equal(RamanMasa[i], parts["Masa"]);
            Assert.Equal(RamanVara[i], parts["Vara"]);
            Assert.Equal(RamanHora[i], parts["Hora"]);
            // The Sun's book Ayana is doubled (Kala + his Chesta).
            Assert.InRange(parts["Ayana"] * (Planets[i] == "Sun" ? 2 : 1), RamanAyana[i] - 0.6, RamanAyana[i] + 0.6);
        }

        AssertKalaWithLuminaryChesta(chart, RamanKala, 0.8);
    }

    [Fact]
    public void Raman_chesta_naisargika_and_drik_reproduce_the_book()
    {
        var result = Shadbala.Compute(RamanChart());
        for (var i = 2; i < Planets.Length; i++)
        {
            var tolerance = Planets[i] == "Mercury" ? 5.0 : 0.8;
            Assert.InRange(Virupas(result, Planets[i], "Chesta"), RamanChesta[i] - tolerance, RamanChesta[i] + tolerance);
        }

        AssertComponent(RamanChart(), "Naisargika", RamanNaisargika, 0.02);
        AssertComponent(RamanChart(), "Drik", RamanDrik, 0.05);
    }

    [Fact]
    public void Raman_totals_reproduce_the_book_within_one_and_a_half_virupas()
    {
        var result = Shadbala.Compute(RamanChart());
        Assert.True(result.IsComplete);
        Assert.Empty(result.Gaps);

        var expected = RamanTotal.ToArray();
        // Mars: the book's total carries its unreduced Dig (see above); correct only that term.
        expected[2] += ((360.0 - (3.0 * RamanDig[2])) / 3.0) - RamanDig[2];
        for (var i = 0; i < Planets.Length; i++)
        {
            // Mercury's total carries the documented Chesta residual (up to 5 virupas).
            var tolerance = Planets[i] == "Mercury" ? 6.0 : 1.5;
            var total = result.Planets[i].TotalRupas * Shadbala.VirupasPerRupa;
            Assert.InRange(total, expected[i] - tolerance, expected[i] + tolerance);
        }
    }

    [Fact]
    public void Jain_example_reproduces_the_book_from_this_engines_own_ephemeris()
    {
        var chart = JainChart();
        var result = Shadbala.Compute(chart);

        for (var i = 0; i < Planets.Length; i++)
        {
            var sthana = Parts(ShadbalaSthana.Parts(Planets[i], chart.LongitudeByPlanet, chart.AscendantLongitude));
            // 0.1 virupa = 0.3 degree: the analytical ephemeris against the book's.
            Assert.InRange(sthana["Uchcha"], JainUchcha[i] - 0.1, JainUchcha[i] + 0.1);
            if (Planets[i] is "Moon" or "Jupiter" or "Venus" or "Saturn")
                Assert.Equal(JainSaptavargaja[i], sthana["Saptavargaja"], 1);

            var kala = Parts(ShadbalaKala.Parts(Planets[i], chart.LongitudeByPlanet, chart.Moment!, chart.Moment!.Day!));
            Assert.InRange(kala["Natonnata"], JainNatonnata[i] - 0.1, JainNatonnata[i] + 0.1);
            Assert.InRange(kala["Paksha"] * (Planets[i] == "Moon" ? 2 : 1), JainPaksha[i] - 0.05, JainPaksha[i] + 0.05);
            Assert.Equal(JainTribhaga[i], kala["Tribhaga"]);
            Assert.Equal(JainAbda[i], kala["Abda"]);
            Assert.Equal(JainMasa[i], kala["Masa"]);
            Assert.Equal(JainVara[i], kala["Vara"]);
            Assert.Equal(JainHora[i], kala["Hora"]);
            // 0.3: the books' Kranti tables (see remarks). Since astronomy 1.24.0 the planets are of date rather than
            // J2000 (13' earlier in 1981), which leaves Mars 0.204 virupa from the book.
            Assert.InRange(kala["Ayana"] * (Planets[i] == "Sun" ? 2 : 1), JainAyana[i] - 0.3, JainAyana[i] + 0.3);
        }

        AssertComponent(chart, "Dig", JainDig, 0.15);
        AssertComponent(chart, "Drik", JainDrik, 0.15);

        // The book's Kala includes Yuddha (Mercury -0.80, Jupiter +0.80); this engine withholds Yuddha, so compare
        // the book's Kala without it.
        AssertKalaWithLuminaryChesta(chart, JainKala.Select((kala, i) => kala - JainYuddha[i]).ToArray(), 0.3);

        for (var i = 2; i < Planets.Length; i++)
        {
            var tolerance = Planets[i] == "Mercury" ? 5.0 : 1.2;
            Assert.InRange(Virupas(result, Planets[i], "Chesta"), JainChesta[i] - tolerance, JainChesta[i] + tolerance);
        }
    }

    [Fact]
    public void Jain_example_detects_the_books_planetary_war_and_withholds_only_its_yuddha()
    {
        // The book applies Yuddha Bala to Mercury and Jupiter (within one degree in Virgo). The victor needs the
        // planets' latitudes, so this engine reports exactly those two as partial and nothing else.
        var result = Shadbala.Compute(JainChart());

        Assert.False(result.IsComplete);
        var gap = Assert.Single(result.Gaps);
        Assert.Equal(Shadbala.SubParts.Yuddha, gap.Path);
        Assert.Equal(KundaliCalculationReasons.RequiresPlanetaryLatitude, gap.Reason);
        foreach (var planet in result.Planets)
        {
            var atWar = planet.Planet is "Mercury" or "Jupiter";
            Assert.Equal(atWar ? [Shadbala.SubParts.Yuddha] : [], planet.ComponentsWithheld);
            Assert.Equal(Shadbala.AllComponents, planet.ComponentsInTotal);
        }
    }

    [Fact]
    public void Production_dig_differs_from_the_books_only_by_the_house_frame()
    {
        // Saturn, Mercury and Jupiter are measured from the 1st and 7th cusps, which both frames share, so they agree
        // exactly; the others move by at most the angle between the equal 4th/10th cusp and the IC/MC, / 3.
        foreach (var (sripati, equal) in new[] { (RamanChart(), RamanChart(sripati: false)), (JainChart(), JainChart(false)) })
        {
            var book = Shadbala.Compute(sripati);
            var production = Shadbala.Compute(equal);
            var offset = PlanetaryDignity.AngularSeparation(sripati.MidheavenLongitude!.Value,
                KundaliEngine.Normalize(sripati.AscendantLongitude!.Value + 270.0)) / 3.0;
            foreach (var planet in Planets)
            {
                var difference = Math.Abs(Virupas(book, planet, "Dig") - Virupas(production, planet, "Dig"));
                if (planet is "Saturn" or "Mercury" or "Jupiter")
                    Assert.Equal(0.0, difference, 6);
                else
                    Assert.True(difference <= offset + 1e-9, $"{planet}: {difference} > {offset}");
            }
        }
    }

    private static void AssertComponent(ShadbalaChart chart, string component, double[] expected, double tolerance)
    {
        var result = Shadbala.Compute(chart);
        for (var i = 0; i < Planets.Length; i++)
        {
            var actual = Virupas(result, Planets[i], component);
            Assert.True(Math.Abs(actual - expected[i]) <= tolerance,
                $"{component} of {Planets[i]}: expected {expected[i]} +/- {tolerance}, got {actual:0.###}");
        }
    }

    /// <summary>The books fold the luminaries' Chesta into Kala; compare Kala + Chesta for them, Kala for the rest.</summary>
    private static void AssertKalaWithLuminaryChesta(ShadbalaChart chart, double[] expected, double tolerance)
    {
        var result = Shadbala.Compute(chart);
        for (var i = 0; i < Planets.Length; i++)
        {
            var actual = Virupas(result, Planets[i], "Kala")
                         + (Planets[i] is "Sun" or "Moon" ? Virupas(result, Planets[i], "Chesta") : 0.0);
            Assert.True(Math.Abs(actual - expected[i]) <= tolerance,
                $"Kala of {Planets[i]}: expected {expected[i]} +/- {tolerance}, got {actual:0.###}");
        }
    }

    private static double Virupas(Shadbala.Result result, string planet, string component) =>
        result.Planets.Single(strength => strength.Planet == planet).Components
            .Single(score => score.Component == component).Rupas * Shadbala.VirupasPerRupa;

    private static Dictionary<string, double> Parts(IReadOnlyList<ShadbalaPart> parts) =>
        parts.ToDictionary(part => part.Name, part => part.Virupas, StringComparer.Ordinal);

    private static ShadbalaMoment Moment(DateOnly date, TimeOnly time, string zone, decimal latitude,
        decimal longitude)
    {
        var services = Astronomy.Value;
        return ShadbalaMomentCalculator.For(
            new KundaliCalculationRequest(date, BirthTimeMode.Known, time, latitude, longitude, zone, "Lahiri"),
            services.GetRequiredService<IEphemeris>(), services.GetRequiredService<ISunEventCalculator>(),
            services.GetRequiredService<IAyanamsa>())!;
    }

    /// <summary>Sidereal midheaven from apparent sidereal time and true obliquity (test-only: Sripati cusps).</summary>
    private static double Midheaven(double julianDayUt, double longitude, double ayanamsa)
    {
        var julianDayTt = Coordinates.TimeScales.UtToTt(julianDayUt);
        var (nutation, _) = Coordinates.PrecessionNutation.Nutation(julianDayTt);
        var epsilon = Coordinates.PrecessionNutation.TrueObliquityDegrees(julianDayTt) * Math.PI / 180.0;
        var ramc = (Coordinates.SiderealTime.LocalMeanSiderealTimeDegrees(
            new MyVedicStar.Astronomy.Core.JulianDayUt(julianDayUt), longitude) + (nutation * Math.Cos(epsilon)))
            * Math.PI / 180.0;
        var midheaven = Math.Atan2(Math.Sin(ramc), Math.Cos(ramc) * Math.Cos(epsilon)) * 180.0 / Math.PI;
        return KundaliEngine.Normalize(midheaven - ayanamsa);
    }

    private static double Dms(int degrees, int minutes, int seconds) => degrees + (minutes / 60.0) + (seconds / 3600.0);
}
