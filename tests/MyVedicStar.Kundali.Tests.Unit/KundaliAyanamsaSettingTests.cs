using MyVedicStar.Astronomy.Calculation;
using MyVedicStar.Astronomy.Core;
using MyVedicStar.Kundali.Calculation;
using MyVedicStar.VedicProfiles.Shared;
using NodaTime;
using AyanamsaFormula = MyVedicStar.Astronomy.Coordinates.Ayanamsa;

namespace MyVedicStar.Kundali.Tests.Unit;

/// <summary>
/// The account's ayanamsa setting reaches the calculation. Before this, every section was read in the host's Lahiri
/// whatever the reader chose, while the published conventions named the chosen ayanamsa.
/// </summary>
public sealed class KundaliAyanamsaSettingTests
{
    private static readonly DateOnly BirthDate = new(1992, 10, 13);
    private static readonly double BirthJulianDay =
        JulianDay.FromInstant(Instant.FromUtc(1992, 10, 13, 6, 45));

    private static KundaliCalculationRequest Request(string ayanamsa) =>
        new(BirthDate, BirthTimeMode.Known, new TimeOnly(6, 45), 13.0827m, 80.2707m, "UTC", ayanamsa);

    [Theory]
    [InlineData("lahiri", "lahiri")]
    [InlineData("LAHIRI", "lahiri")]
    [InlineData("raman", "raman")]
    [InlineData("krishnamurti", "krishnamurti")]
    [InlineData("true-chitra", "true-chitra")]
    [InlineData("", "lahiri")]
    [InlineData(null, "lahiri")]
    [InlineData("fagan-bradley", "lahiri")]
    public void Effective_names_the_ayanamsa_actually_calculated_with(string? setting, string expected) =>
        Assert.Equal(expected, KundaliAyanamsas.Effective(setting));

    [Fact]
    public void Lahiri_keeps_the_hosts_lahiri()
    {
        var host = new FixedAyanamsa(24.0);
        Assert.Same(host, KundaliAyanamsas.Resolve(host, "lahiri"));
    }

    [Theory]
    [InlineData("raman", AyanamsaKind.Raman)]
    [InlineData("krishnamurti", AyanamsaKind.Krishnamurti)]
    [InlineData("true-chitra", AyanamsaKind.TrueChitra)]
    public void Raman_krishnamurti_and_true_chitra_use_the_astronomy_package_definitions(string setting, AyanamsaKind kind)
    {
        var resolved = KundaliAyanamsas.Resolve(new FixedAyanamsa(24.0), setting);
        Assert.Equal(AyanamsaFormula.For(kind, BirthJulianDay), resolved.GetDegrees(BirthJulianDay), 12);
    }

    [Fact]
    public void The_three_definitions_differ_by_their_published_offsets()
    {
        // Lahiri ≈ 23°47′, Raman ≈ 22°21′, KP ≈ 23°41′ in 1992: Raman sits about 1°26′ below Lahiri and KP about 6′ below.
        var lahiri = AyanamsaFormula.For(AyanamsaKind.Lahiri, BirthJulianDay);
        var raman = KundaliAyanamsas.Resolve(new FixedAyanamsa(lahiri), "raman").GetDegrees(BirthJulianDay);
        var kp = KundaliAyanamsas.Resolve(new FixedAyanamsa(lahiri), "krishnamurti").GetDegrees(BirthJulianDay);
        Assert.InRange(lahiri - raman, 1.40, 1.48);
        Assert.InRange(lahiri - kp, 0.05, 0.15);
        // True Chitra (Spica at 180°) sits within a couple of minutes below Lahiri, the mean Chitrapaksha value.
        var trueChitra = KundaliAyanamsas.Resolve(new FixedAyanamsa(lahiri), "true-chitra").GetDegrees(BirthJulianDay);
        Assert.InRange((lahiri - trueChitra) * 3600.0, 10.0, 120.0);
    }

    [Theory]
    [InlineData("lahiri", null, "lahiri")]
    [InlineData("raman", AyanamsaKind.Raman, "raman")]
    [InlineData("krishnamurti", AyanamsaKind.Krishnamurti, "krishnamurti")]
    [InlineData("true-chitra", AyanamsaKind.TrueChitra, "true-chitra")]
    public void Natal_longitudes_are_read_in_the_requested_ayanamsa(string setting, AyanamsaKind? kind,
        string published)
    {
        const double hostLahiri = 24.0;
        var engine = new KundaliEngine(new FixedEphemeris(100.0, 200.0), new FixedAyanamsa(hostLahiri));

        var result = engine.Calculate(Request(setting));

        var ayanamsa = kind is { } k ? AyanamsaFormula.For(k, BirthJulianDay) : hostLahiri;
        Assert.Equal(100.0 - ayanamsa, result.SiderealSunLongitude!.Value, 6);
        Assert.Equal(200.0 - ayanamsa, result.SiderealMoonLongitude!.Value, 6);
        Assert.Equal(published, result.Conventions.Ayanamsa);
    }

    [Fact]
    public void Transits_are_read_in_the_same_ayanamsa_as_the_natal_chart()
    {
        var calculator = new TransitCalculator(new TropicalGrahaProvider(150.0), new FixedAyanamsa(24.0));
        var instant = Instant.FromUtc(2026, 1, 1, 0, 0);
        var julianDay = JulianDay.FromInstant(instant);

        var lahiriSun = calculator.For("lahiri").AllPositions(instant).Single(p => p.Graha == "Sun").Longitude;
        var ramanSun = calculator.For("raman").AllPositions(instant).Single(p => p.Graha == "Sun").Longitude;

        Assert.Equal(150.0 - 24.0, lahiriSun!.Value, 9);
        Assert.Equal(150.0 - AyanamsaFormula.For(AyanamsaKind.Raman, julianDay), ramanSun!.Value, 9);
    }

    private sealed class FixedEphemeris(double sun, double moon) : IEphemeris
    {
        public double GetSunLongitude(double julianDayUt) => sun;
        public double GetMoonLongitude(double julianDayUt) => moon;
        public EquatorialCoordinates GetSunEquatorial(double julianDayUt) => new(0, 0);
        public LunarEquatorialCoordinates GetMoonEquatorial(double julianDayUt) => new(0, 0, 0.9);
    }

    private sealed class FixedAyanamsa(double degrees) : IAyanamsa
    {
        public double GetDegrees(double julianDayUt) => degrees;
    }

    /// <summary>Every graha at one tropical longitude, converted with the ayanamsa it is given.</summary>
    private sealed class TropicalGrahaProvider(double tropical) : IGrahaPositionsProvider
    {
        public GrahaSupport GetSupport() => new(Enum.GetValues<Graha>()
            .Select(graha => new GrahaSupportEntry(graha, true, null)).ToArray());

        public IReadOnlyList<GrahaPosition> GetSiderealPositions(double julianDayUt, double ayanamsaDegrees) =>
            Enum.GetValues<Graha>().Select(graha =>
            {
                var longitude = tropical - ayanamsaDegrees;
                return new GrahaPosition(graha, longitude, (int)(longitude / 30), longitude % 30, false, 1d,
                    GrahaReasonCodes.Validated, null);
            }).ToArray();
    }
}
