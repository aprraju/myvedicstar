using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using MyVedicStar.Astronomy.Calculation;
using MyVedicStar.Kundali.Calculation;
using MyVedicStar.VedicProfiles.Shared;
using Xunit.Abstractions;

namespace MyVedicStar.Kundali.Tests.Unit;

/// <summary>
/// The natal ascendant: the method against the checked-in Swiss Ephemeris references, the publication gate, and the
/// sidereal value the engine publishes for a real chart.
/// </summary>
public sealed class AscendantTests(ITestOutputHelper output)
{
    private const double ArcsecondsPerDegree = 3600.0;

    /// <summary>
    /// Bengaluru, 14 May 1990 06:45 IST (01:15 UT). Swiss Ephemeris 3.02.00 (Astrodienst swetest, <c>-sid1</c> Lahiri):
    /// ayanamsa 23°43'32.5875", sidereal ascendant 41°11'56.7973" (Taurus 11°11'57").
    /// https://www.astro.com/cgi/swetest.cgi?arg=-b14.5.1990+-ut1:15:00+-p0+-sid1+-house77.5946,12.9716,W+-fPL
    /// </summary>
    private static readonly KundaliCalculationRequest Bengaluru = new(new DateOnly(1990, 5, 14), BirthTimeMode.Known,
        new TimeOnly(6, 45), 12.9716m, 77.5946m, "Asia/Kolkata", "Lahiri");

    private const double SwissLahiriAyanamsa = 23 + (43 / 60.0) + (32.5875 / ArcsecondsPerDegree);
    private const double SwissSiderealAscendant = 41 + (11 / 60.0) + (56.7973 / ArcsecondsPerDegree);

    [Fact]
    public void The_checked_in_reference_set_is_cited_and_spans_both_hemispheres_and_three_centuries()
    {
        var references = CheckedInReferences();

        Assert.True(references.Count >= 10, "The gate needs a set of charts, not one.");
        Assert.All(references, reference =>
        {
            Assert.Contains("Swiss Ephemeris", reference.Source);
            Assert.Contains("https://www.astro.com/cgi/swetest.cgi", reference.Source);
            Assert.Equal(1.0, reference.ToleranceArcseconds);
        });
        Assert.Contains(references, reference => reference.LatitudeDegrees < -50);
        Assert.Contains(references, reference => reference.LatitudeDegrees > 60);
        Assert.Contains(references, reference => reference.LongitudeDegrees < -100);
        Assert.Contains(references, reference => reference.JulianDayUt < 2415020.5);  // before 1900
        Assert.Contains(references, reference => reference.JulianDayUt > 2469000.0);  // 2049
    }

    [Fact]
    public void Every_checked_in_reference_is_reproduced_within_its_tolerance()
    {
        foreach (var reference in CheckedInReferences())
        {
            var residual = AscendantCalculator.ResidualArcseconds(reference);
            Assert.True(residual <= reference.ToleranceArcseconds,
                $"JD {reference.JulianDayUt} at ({reference.LatitudeDegrees}, {reference.LongitudeDegrees}): "
                + $"{residual:0.###} arcsec against a {reference.ToleranceArcseconds} arcsec budget.");
        }

        var validation = AscendantCalculator.Validate(CheckedInReferences());
        output.WriteLine($"Worst residual against the reference set: {validation.WorstResidualArcseconds:0.000} arcsec");
        Assert.True(validation.Validated);
        Assert.InRange(validation.WorstResidualArcseconds!.Value, 0, 1.0);
    }

    [Fact]
    public void A_single_reference_outside_its_tolerance_closes_the_gate_for_every_chart()
    {
        var references = CheckedInReferences().ToList();
        references[0] = references[0] with
        {
            TropicalAscendantDegrees = references[0].TropicalAscendantDegrees + (5 / ArcsecondsPerDegree)
        };

        var validation = AscendantCalculator.Validate(references);

        Assert.False(validation.Validated);
        Assert.False(validation.Covers(12.97));
    }

    [Fact]
    public void No_references_means_nothing_is_validated()
    {
        var validation = AscendantCalculator.Validate([]);

        Assert.False(validation.Validated);
        Assert.Equal(0, validation.ReferenceCount);
        Assert.False(validation.Covers(0));
    }

    [Fact]
    public void Latitudes_beyond_the_proven_band_are_not_covered()
    {
        var validation = AscendantCalculator.Validate(CheckedInReferences());

        Assert.True(validation.Covers(64.0));
        Assert.True(validation.Covers(-54.0));
        // Above the polar limit the ascendant is not a well-defined point, whatever the references cover.
        Assert.False(validation.Covers(69.65));
        Assert.False(validation.Covers(-78.0));
    }

    [Fact]
    public void The_engine_publishes_the_sidereal_ascendant_swiss_ephemeris_gives_for_a_real_chart()
    {
        // The Swiss Ephemeris Lahiri value is injected so this compares the ascendant alone, to one arcsecond.
        var engine = new KundaliEngine(new FixedEphemeris(100.0, 20.0), new FixedAyanamsa(SwissLahiriAyanamsa))
        {
            AscendantReferences = CheckedInReferences()
        };

        var result = engine.Calculate(Bengaluru);

        Assert.NotNull(result.SiderealAscendantLongitude);
        Assert.Equal(1, KundaliEngine.SignOf(result.SiderealAscendantLongitude!.Value)); // Taurus
        Assert.InRange(Math.Abs(result.SiderealAscendantLongitude.Value - SwissSiderealAscendant) * ArcsecondsPerDegree,
            0, 1.0);
        Assert.DoesNotContain(result.Gaps, gap => gap.Path == KundaliEngine.AscendantPath);
    }

    [Fact]
    public void Under_the_production_analytical_ayanamsa_the_ascendant_agrees_with_swiss_ephemeris_lahiri()
    {
        using var provider = new ServiceCollection().AddAstronomy().BuildServiceProvider();
        var engine = new KundaliEngine(provider.GetRequiredService<IEphemeris>(),
            provider.GetRequiredService<IAyanamsa>())
        {
            AscendantReferences = CheckedInReferences()
        };

        var result = engine.Calculate(Bengaluru);

        // Ascendant to well under an arcsecond; any remaining difference is the two Lahiri definitions, which differ
        // by arcseconds - far inside the sign and nakshatra the page shows (Taurus 11°12', Rohini).
        Assert.NotNull(result.SiderealAscendantLongitude);
        var difference = Math.Abs(result.SiderealAscendantLongitude!.Value - SwissSiderealAscendant) * ArcsecondsPerDegree;
        output.WriteLine($"Analytical Lahiri ascendant vs Swiss Ephemeris Lahiri: {difference:0.000} arcsec");
        Assert.InRange(difference, 0, 30.0);
    }

    [Fact]
    public void Without_references_the_engine_computes_nothing_and_says_the_ascendant_is_unvalidated()
    {
        var engine = new KundaliEngine(new FixedEphemeris(100.0, 20.0), new FixedAyanamsa(SwissLahiriAyanamsa));

        var result = engine.Calculate(Bengaluru);

        Assert.Null(result.SiderealAscendantLongitude);
        var gap = Assert.Single(result.Gaps, g => g.Path == KundaliEngine.AscendantPath);
        Assert.Equal(KundaliCalculationReasons.UnvalidatedReference, gap.Reason);
    }

    [Theory]
    [InlineData(BirthTimeMode.Approximate)]
    [InlineData(BirthTimeMode.Unknown)]
    public void An_inexact_birth_time_withholds_the_ascendant_for_that_reason_even_with_references(BirthTimeMode mode)
    {
        var engine = new KundaliEngine(new FixedEphemeris(100.0, 20.0), new FixedAyanamsa(SwissLahiriAyanamsa))
        {
            AscendantReferences = CheckedInReferences()
        };

        var result = engine.Calculate(Bengaluru with { BirthTimeMode = mode, BirthTime = null });

        Assert.Null(result.SiderealAscendantLongitude);
        var gap = Assert.Single(result.Gaps, g => g.Path == KundaliEngine.AscendantPath);
        Assert.Equal(KundaliCalculationReasons.RequiresExactBirthTime, gap.Reason);
    }

    [Fact]
    public void A_birth_place_beyond_the_proven_latitudes_is_withheld_as_unvalidated()
    {
        var engine = new KundaliEngine(new FixedEphemeris(100.0, 20.0), new FixedAyanamsa(SwissLahiriAyanamsa))
        {
            AscendantReferences = CheckedInReferences()
        };

        // Tromsø, 69.65 N: north of the polar limit.
        var result = engine.Calculate(Bengaluru with { Latitude = 69.6492m, Longitude = 18.9553m });

        Assert.Null(result.SiderealAscendantLongitude);
        Assert.Equal(KundaliCalculationReasons.UnvalidatedReference,
            Assert.Single(result.Gaps, g => g.Path == KundaliEngine.AscendantPath).Reason);
    }

    [Fact]
    public void The_annual_chart_publishes_the_return_ascendant_and_the_muntha_from_the_natal_ascendant()
    {
        using var provider = new ServiceCollection().AddAstronomy().BuildServiceProvider();
        var engine = new KundaliEngine(provider.GetRequiredService<IEphemeris>(),
            provider.GetRequiredService<IAyanamsa>())
        {
            AscendantReferences = CheckedInReferences()
        };

        var natal = engine.Calculate(Bengaluru);
        var chart = engine.CalculateAnnualChart(Bengaluru, 2026);

        // Natal ascendant in Taurus (1); 36 completed years; 36 mod 12 = 0, so the Muntha is back in Taurus.
        Assert.Equal(36, chart.CompletedYears);
        Assert.Equal(1, KundaliEngine.SignOf(natal.SiderealAscendantLongitude!.Value));
        Assert.Equal(1, chart.MunthaSign);

        // The annual ascendant is the ascendant for the birth place at the return instant - the same calculator, the
        // same gate, a different instant.
        Assert.NotNull(chart.AnnualAscendantSiderealLongitude);
        var returnJd = (chart.ReturnInstantUtc!.Value.UtcDateTime - new DateTime(2000, 1, 1, 12, 0, 0,
            DateTimeKind.Utc)).TotalDays + 2451545.0;
        var expected = KundaliEngine.Normalize(AscendantCalculator.TropicalLongitude(returnJd, 12.9716, 77.5946)
            - chart.AyanamsaDegrees!.Value);
        Assert.Equal(expected, chart.AnnualAscendantSiderealLongitude!.Value, 4);

        Assert.DoesNotContain(chart.Gaps, gap => gap.Path == KundaliAnnualChartPaths.Ascendant);
        Assert.DoesNotContain(chart.Gaps, gap => gap.Path == KundaliAnnualChartPaths.Muntha);
        // Without graha references loaded here the seven grahas at the return are withheld, so the lord of the year,
        // which is chosen from their Pancha-vargiya bala, inherits that gate rather than being guessed.
        Assert.Null(chart.YearLord);
        Assert.Equal(KundaliCalculationReasons.UnvalidatedReference,
            Assert.Single(chart.Gaps, gap => gap.Path == KundaliAnnualChartPaths.YearLord).Reason);
    }

    [Fact]
    public void The_muntha_advances_one_sign_per_completed_year()
    {
        using var provider = new ServiceCollection().AddAstronomy().BuildServiceProvider();
        var engine = new KundaliEngine(provider.GetRequiredService<IEphemeris>(),
            provider.GetRequiredService<IAyanamsa>())
        {
            AscendantReferences = CheckedInReferences()
        };

        // 1991: 1 completed year, Gemini (2). 2000: 10, Pisces (11). 2003: 13, Gemini again.
        Assert.Equal(2, engine.CalculateAnnualChart(Bengaluru, 1991).MunthaSign);
        Assert.Equal(11, engine.CalculateAnnualChart(Bengaluru, 2000).MunthaSign);
        Assert.Equal(2, engine.CalculateAnnualChart(Bengaluru, 2003).MunthaSign);
    }

    /// <summary>The repository's checked-in reference set, read exactly as the deployment reads it.</summary>
    internal static IReadOnlyList<AscendantReference> CheckedInReferences()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null
               && !File.Exists(Path.Combine(directory.FullName, "astronomy", "ascendant-references.json")))
            directory = directory.Parent;

        Assert.NotNull(directory);
        var json = File.ReadAllText(Path.Combine(directory!.FullName, "astronomy", "ascendant-references.json"));
        return JsonSerializer.Deserialize<List<AscendantReference>>(json,
                   new JsonSerializerOptions { PropertyNamingPolicy = JsonNamingPolicy.CamelCase })
               ?? throw new InvalidOperationException("The ascendant reference set is empty.");
    }

    /// <summary>Fixed tropical Sun/Moon: the ascendant does not use them, so they only keep the engine's other paths quiet.</summary>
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
}
