using Microsoft.Extensions.DependencyInjection;
using MyVedicStar.Astronomy.Calculation;
using MyVedicStar.Kundali.Calculation;
using MyVedicStar.VedicProfiles.Shared;

namespace MyVedicStar.Kundali.Tests.Unit;

/// <summary>
/// KUN-14 (api#210): the sidereal solar return and the annual chart cast at it.
/// </summary>
public sealed class VarshaphalCalculationTests
{
    private const double J2000 = 2451545.0;

    private static readonly KundaliCalculationRequest Birth = new(new DateOnly(1985, 8, 14), BirthTimeMode.Known,
        new TimeOnly(5, 30), 17.385m, 78.4867m, "Asia/Kolkata", "Lahiri");

    [Fact]
    public void The_return_lands_where_an_ideal_uniform_sun_says_it_must()
    {
        // A Sun moving exactly one revolution per sidereal year, with no ayanamsa: the return is the birth instant plus
        // whole sidereal years.
        var engine = new KundaliEngine(new LinearSun(), new FixedAyanamsa(0));

        var chart = engine.CalculateAnnualChart(Birth, 2026);

        var birthJd = JulianDayOf(new DateTimeOffset(1985, 8, 14, 0, 0, 0, TimeSpan.Zero));
        var expectedJd = birthJd + (41 * SiderealYearDays);
        Assert.NotNull(chart.ReturnInstantUtc);
        Assert.Equal(expectedJd, JulianDayOf(chart.ReturnInstantUtc!.Value), 3);
        Assert.Equal(41, chart.CompletedYears);
    }

    [Fact]
    public void The_search_converges_on_a_non_uniform_sun_and_the_sun_is_back_at_its_natal_longitude()
    {
        // An eccentric Sun (plus or minus two degrees of equation of centre) makes the constant-slope Newton step
        // inexact; the result must still put the Sun back on its natal longitude.
        var ephemeris = new EccentricSun();
        var engine = new KundaliEngine(ephemeris, new FixedAyanamsa(23.5));

        var chart = engine.CalculateAnnualChart(Birth, 2026);

        Assert.NotNull(chart.ReturnInstantUtc);
        var atReturn = ephemeris.GetSunLongitude(JulianDayOf(chart.ReturnInstantUtc!.Value)) - 23.5;
        Assert.True(Math.Abs(Signed(atReturn, chart.NatalSunSiderealLongitude!.Value)) < 3.0 / 3600);
    }

    [Fact]
    public void With_the_real_analytical_ephemeris_the_return_falls_on_the_birthday_and_matches_the_natal_sun()
    {
        using var provider = new ServiceCollection().AddAstronomy().BuildServiceProvider();
        var ephemeris = provider.GetRequiredService<IEphemeris>();
        var ayanamsa = provider.GetRequiredService<IAyanamsa>();
        var engine = new KundaliEngine(ephemeris, ayanamsa)
        {
            GrahaProvider = provider.GetRequiredService<IGrahaPositionsProvider>(),
        };

        var chart = engine.CalculateAnnualChart(Birth, 2026);

        Assert.NotNull(chart.ReturnInstantUtc);
        var returnUtc = chart.ReturnInstantUtc!.Value;
        // A sidereal return drifts about a day per 70 years against the civil birthday, so after 41 years it is still
        // within two days of 14 August.
        Assert.InRange((returnUtc - new DateTimeOffset(2026, 8, 13, 0, 0, 0, TimeSpan.Zero)).TotalDays, -1, 2);

        var julianDay = JulianDayOf(returnUtc);
        var siderealSun = ephemeris.GetSunLongitude(julianDay) - ayanamsa.GetDegrees(julianDay);
        Assert.True(Math.Abs(Signed(siderealSun, chart.NatalSunSiderealLongitude!.Value)) < 3.0 / 3600);
        // All nine grahas are accounted for at the return: published, or withheld by the same gate as the natal chart
        // (with no reference values loaded here, the gate withholds them) - and every withheld one has an annual gap.
        Assert.Equal(9, chart.Grahas!.Grahas.Count);
        foreach (var withheld in chart.Grahas.Withheld)
            Assert.Contains(chart.Gaps, gap => gap.Path == KundaliAnnualChartPaths.Graha(withheld.Graha));
    }

    [Fact]
    public void Without_ascendant_references_the_ascendant_and_muntha_are_withheld_with_the_natal_ascendant_reason()
    {
        var engine = new KundaliEngine(new LinearSun(), new FixedAyanamsa(0));

        var chart = engine.CalculateAnnualChart(Birth, 2026);

        foreach (var path in new[] { KundaliAnnualChartPaths.Ascendant, KundaliAnnualChartPaths.Muntha })
            Assert.Contains(chart.Gaps, gap => gap.Path == path
                && gap.Reason == KundaliCalculationReasons.UnvalidatedReference);
        Assert.Null(chart.AnnualAscendantSiderealLongitude);
        Assert.Null(chart.MunthaSign);

        // The lord of the year is chosen from the natal and annual ascendants, so it inherits their gate and its reason.
        Assert.Contains(chart.Gaps, gap => gap.Path == KundaliAnnualChartPaths.YearLord
            && gap.Reason == KundaliCalculationReasons.UnvalidatedReference);
        Assert.Null(chart.YearLord);
    }

    [Fact]
    public void An_inexact_birth_time_yields_no_return_and_says_why()
    {
        var engine = new KundaliEngine(new LinearSun(), new FixedAyanamsa(0));

        var chart = engine.CalculateAnnualChart(Birth with { BirthTimeMode = BirthTimeMode.Unknown, BirthTime = null },
            2026);

        Assert.Null(chart.ReturnInstantUtc);
        Assert.Contains(chart.Gaps, gap => gap.Path == KundaliAnnualChartPaths.ReturnInstant
            && gap.Reason == KundaliCalculationReasons.RequiresExactBirthTime);
    }

    [Fact]
    public void A_known_return_is_used_as_given_and_not_searched_for_again()
    {
        var known = new DateTimeOffset(2026, 8, 14, 1, 2, 3, TimeSpan.Zero);
        var engine = new KundaliEngine(new LinearSun(), new FixedAyanamsa(0));

        var chart = engine.CalculateAnnualChart(Birth, 2026, known);

        Assert.Equal(known, chart.ReturnInstantUtc);
    }

    private const double SiderealYearDays = 365.256363;
    private const double MeanMotion = 360.0 / SiderealYearDays;

    /// <summary><paramref name="longitude"/> minus <paramref name="target"/>, wrapped into [-180, 180).</summary>
    private static double Signed(double longitude, double target)
    {
        var difference = (((longitude - target) % 360.0) + 540.0) % 360.0 - 180.0;
        return difference;
    }

    private static double JulianDayOf(DateTimeOffset instant) =>
        (instant.UtcDateTime - new DateTime(2000, 1, 1, 12, 0, 0, DateTimeKind.Utc)).TotalDays + J2000;

    /// <summary>Sun moving uniformly at the mean sidereal rate.</summary>
    private sealed class LinearSun : IEphemeris
    {
        public double GetSunLongitude(double julianDayUt) =>
            Wrap(280.0 + ((julianDayUt - J2000) * MeanMotion));

        public double GetMoonLongitude(double julianDayUt) => 0;
        public EquatorialCoordinates GetSunEquatorial(double julianDayUt) => new(0, 0);
        public LunarEquatorialCoordinates GetMoonEquatorial(double julianDayUt) => new(0, 0, 0.9);
    }

    /// <summary>Sun with a two-degree equation of centre, so its daily motion varies through the year.</summary>
    private sealed class EccentricSun : IEphemeris
    {
        public double GetSunLongitude(double julianDayUt)
        {
            var mean = 280.0 + ((julianDayUt - J2000) * MeanMotion);
            return Wrap(mean + (2.0 * Math.Sin(mean * Math.PI / 180.0)));
        }

        public double GetMoonLongitude(double julianDayUt) => 0;
        public EquatorialCoordinates GetSunEquatorial(double julianDayUt) => new(0, 0);
        public LunarEquatorialCoordinates GetMoonEquatorial(double julianDayUt) => new(0, 0, 0.9);
    }

    private sealed class FixedAyanamsa(double degrees) : IAyanamsa
    {
        public double GetDegrees(double julianDayUt) => degrees;
    }

    private static double Wrap(double degrees) => ((degrees % 360.0) + 360.0) % 360.0;
}
