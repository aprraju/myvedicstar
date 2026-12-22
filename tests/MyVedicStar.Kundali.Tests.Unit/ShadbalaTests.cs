namespace MyVedicStar.Kundali.Tests.Unit;

using MyVedicStar.Kundali.Calculation;

public sealed class ShadbalaTests
{
    private static readonly IReadOnlyDictionary<string, double> Chart =
        new Dictionary<string, double>(StringComparer.Ordinal)
        {
            ["Sun"] = 10.0,
            ["Moon"] = 100.0,
            ["Mars"] = 200.0,
            ["Mercury"] = 250.0,
            ["Jupiter"] = 300.0,
            ["Venus"] = 60.0,
            ["Saturn"] = 330.0
        };

    [Fact]
    public void Every_scored_planet_is_scored()
    {
        var result = Shadbala.Compute(Chart);

        Assert.Equal(Shadbala.ScoredPlanets.Count, result.Planets.Count);
        Assert.Equal(Shadbala.ScoredPlanets, result.Planets.Select(planet => planet.Planet));
    }

    [Fact]
    public void Total_is_the_sum_of_the_components_that_count_toward_it()
    {
        // The reconciliation the contract requires: a total that does not match its parts is a defect, not a rounding
        // difference, so it is asserted exactly. It sums only components that COUNT - previously this summed every
        // component including Dig's placeholder zero, which made the total correct only for a reader who also read a
        // list of English strings. Now the exclusion is structural: the same flag the total uses is the one asserted here.
        foreach (var planet in Shadbala.Compute(Chart).Planets)
        {
            var counting = planet.Components.Where(component => component.CountsTowardTotal)
                .Sum(component => component.Rupas);

            Assert.Equal(counting, planet.TotalRupas, 10);
        }
    }

    [Fact]
    public void Only_computed_components_count_toward_the_total()
    {
        foreach (var planet in Shadbala.Compute(Chart).Planets)
        {
            foreach (var component in planet.Components)
            {
                var expected = string.Equals(component.State, Shadbala.ComponentStates.Computed, StringComparison.Ordinal);
                Assert.Equal(expected, component.CountsTowardTotal);
            }
        }
    }

    [Fact]
    public void Kala_and_Chesta_are_withheld_with_reasons_never_silently_absent()
    {
        var result = Shadbala.Compute(Chart);

        // A positions-only chart (no birth moment) cannot have Kala or Chesta; they are named, not zeroed. If these
        // assertions ever read 'empty', the section has started presenting a partial total as complete.
        Assert.False(result.IsComplete);
        Assert.Contains("Kala", result.ComponentsWithheld);
        Assert.Contains("Chesta", result.ComponentsWithheld);

        foreach (var planet in result.Planets)
        {
            Assert.False(planet.IsComplete);
            Assert.Contains("Kala", planet.ComponentsWithheld);
            Assert.Contains("Chesta", planet.ComponentsWithheld);
            Assert.DoesNotContain("Kala", planet.Components.Select(component => component.Component));
            Assert.DoesNotContain("Chesta", planet.Components.Select(component => component.Component));
        }
    }

    [Fact]
    public void Threshold_ratio_divides_total_by_the_required_rupas()
    {
        foreach (var planet in Shadbala.Compute(Chart).Planets)
        {
            Assert.NotNull(planet.RequiredRupas);
            Assert.NotNull(planet.RatioToThreshold);
            Assert.Equal(planet.TotalRupas / planet.RequiredRupas!.Value, planet.RatioToThreshold!.Value, 10);
            Assert.Equal(planet.RequiredRupas!.Value - planet.TotalRupas, planet.RupasToThreshold!.Value, 10);
        }
    }

    [Fact]
    public void A_missing_planet_is_an_error_rather_than_a_zero()
    {
        // Scoring an absent planet at zero would produce a plausible, wrong strength. Refusing is the correct behaviour
        // and this test is what stops a future 'be lenient' refactor.
        var incomplete = new Dictionary<string, double>(StringComparer.Ordinal)
        {
            ["Sun"] = 10.0,
            ["Moon"] = 100.0
        };

        var error = Assert.Throws<ArgumentException>(() => Shadbala.Compute(incomplete));
        Assert.Contains("Missing sidereal longitude", error.Message);
    }

    [Fact]
    public void Naisargika_follows_the_classical_order()
    {
        // Classical order Sun > Moon > Venus > Jupiter > Mercury > Mars > Saturn. Asserted by NAME rather than by index,
        // because an index assertion silently passes if ScoredPlanets is ever reordered.
        var byPlanet = Shadbala.Compute(Chart).Planets.ToDictionary(
            planet => planet.Planet,
            planet => planet.Components.Single(c => c.Component == "Naisargika").Rupas,
            StringComparer.Ordinal);

        var classicalOrder = new[] { "Sun", "Moon", "Venus", "Jupiter", "Mercury", "Mars", "Saturn" };
        for (var i = 1; i < classicalOrder.Length; i++)
        {
            Assert.True(
                byPlanet[classicalOrder[i - 1]] > byPlanet[classicalOrder[i]],
                $"{classicalOrder[i - 1]} must be naturally stronger than {classicalOrder[i]}");
        }

        Assert.Equal(1.0, byPlanet["Sun"], 10);
    }

    [Fact]
    public void Naisargika_is_chart_independent()
    {
        // Natural strength is a fixed classical ordering; it must not move when positions move.
        var moved = Chart.ToDictionary(pair => pair.Key, pair => (pair.Value + 37.0) % 360.0, StringComparer.Ordinal);

        var before = Shadbala.Compute(Chart).Planets
            .Select(planet => planet.Components.Single(component => component.Component == "Naisargika").Rupas);
        var after = Shadbala.Compute(moved).Planets
            .Select(planet => planet.Components.Single(component => component.Component == "Naisargika").Rupas);

        Assert.Equal(before, after);
    }

    [Fact]
    public void Unit_and_rules_version_are_published()
    {
        var result = Shadbala.Compute(Chart);

        Assert.Equal("rupas", result.Unit);
        Assert.Equal(Shadbala.RulesVersion, result.RulesVersion);
        Assert.Equal(Shadbala.VirupasPerRupa, 60.0);
    }

    [Fact]
    public void Every_component_carries_a_machine_readable_state_and_a_full_chart_produces_all_six()
    {
        var result = Shadbala.Compute(ShadbalaPublishedExampleTests.RamanChart());

        foreach (var planet in result.Planets)
        {
            Assert.Equal(Shadbala.AllComponents, planet.Components.Select(component => component.Component));
            Assert.All(planet.Components, component => Assert.Equal(Shadbala.ComponentStates.Computed, component.State));
            Assert.Empty(planet.ComponentsPlaceholder);
            Assert.Empty(planet.ComponentsExcludedFromTotal);
            Assert.True(planet.IsComplete);
        }
    }

    [Fact]
    public void Without_the_ascendant_dig_and_kendradi_are_withheld_with_its_reason_not_zeroed()
    {
        var full = ShadbalaPublishedExampleTests.RamanChart();
        var result = Shadbala.Compute(full with
        {
            AscendantLongitude = null,
            AscendantWithheldReason = KundaliCalculationReasons.UnvalidatedReference
        });

        Assert.False(result.IsComplete);
        Assert.Contains(result.Gaps, gap => gap is { Path: "Dig", Reason: KundaliCalculationReasons.UnvalidatedReference });
        Assert.Contains(result.Gaps, gap => gap.Path == Shadbala.SubParts.Kendradi);
        foreach (var planet in result.Planets)
        {
            Assert.DoesNotContain(planet.Components, component => component.Component == "Dig");
            Assert.Contains("Dig", planet.ComponentsWithheld);
            Assert.Contains(Shadbala.SubParts.Kendradi, planet.ComponentsWithheld);
            // Kala and Chesta do not need the ascendant and stay computed.
            Assert.Contains("Kala", planet.ComponentsInTotal);
            Assert.Contains("Chesta", planet.ComponentsInTotal);
        }
    }

    [Fact]
    public void Without_a_sunrise_kala_is_withheld_but_chesta_is_not()
    {
        var full = ShadbalaPublishedExampleTests.RamanChart();
        var result = Shadbala.Compute(full with { Moment = full.Moment! with { Day = null } });

        Assert.Contains(result.Gaps, gap => gap is { Path: "Kala", Reason: KundaliCalculationReasons.NoSunriseOrSunset });
        Assert.All(result.Planets, planet =>
        {
            Assert.Contains("Kala", planet.ComponentsWithheld);
            Assert.Contains("Chesta", planet.ComponentsInTotal);
        });
    }

    [Theory]
    [InlineData(190.0, 0.0)]    // deep debilitation
    [InlineData(10.0, 60.0)]    // deep exaltation
    [InlineData(130.0, 20.0)]   // 60 degrees either side gives the same
    [InlineData(250.0, 20.0)]
    public void Uchcha_bala_is_the_distance_from_debilitation_over_three(double sun, double expected)
    {
        var parts = ShadbalaSthana.Parts("Sun", With("Sun", sun), ascendant: null);
        Assert.Equal(expected, parts.Single(part => part.Name == "Uchcha").Virupas, 10);
    }

    [Fact]
    public void Kendradi_counts_whole_signs_from_the_ascendant()
    {
        // Ascendant Aries 29 degrees: Aries/Cancer/Libra/Capricorn are kendras, Taurus panaphara, Gemini apoklima.
        double Kendradi(double sun) => ShadbalaSthana.Parts("Sun", With("Sun", sun), 29.0)
            .Single(part => part.Name == Shadbala.SubParts.Kendradi).Virupas;

        Assert.Equal(60.0, Kendradi(5.0));
        Assert.Equal(60.0, Kendradi(95.0));
        Assert.Equal(30.0, Kendradi(35.0));
        Assert.Equal(15.0, Kendradi(65.0));
    }

    [Theory]
    [InlineData("Sun", 0.0, 4)]       // Sun on the 4th cusp: powerless
    [InlineData("Sun", 180.0, 4)]     // on the 10th: full strength
    [InlineData("Saturn", 0.0, 1)]
    [InlineData("Jupiter", 0.0, 7)]
    [InlineData("Moon", 0.0, 10)]
    public void Dig_bala_is_zero_at_the_powerless_cusp_and_sixty_opposite(string planet, double offset, int house)
    {
        var madhyas = Enumerable.Range(0, 12).Select(index => (17.0 + (30.0 * index)) % 360.0).ToArray();
        var longitude = (madhyas[house - 1] + offset) % 360.0;
        Assert.Equal(offset / 3.0, ShadbalaDig.Virupas(planet, longitude, madhyas), 10);
    }

    [Theory]
    [InlineData("Sun", 30.0, 0.0)]
    [InlineData("Sun", 90.0, 45.0)]
    [InlineData("Sun", 180.0, 60.0)]
    [InlineData("Sun", 240.0, 30.0)]
    [InlineData("Mars", 90.0, 60.0)]
    [InlineData("Mars", 210.0, 60.0)]
    [InlineData("Jupiter", 120.0, 60.0)]
    [InlineData("Jupiter", 240.0, 60.0)]
    [InlineData("Saturn", 60.0, 60.0)]
    [InlineData("Saturn", 270.0, 60.0)]
    [InlineData("Saturn", 330.0, 0.0)]
    public void Drishti_follows_the_classical_degree_table_including_special_aspects(string aspecting, double angle,
        double expected)
    {
        Assert.Equal(expected, ShadbalaDrishti.Value(aspecting, 10.0, 10.0 + angle), 10);
    }

    [Fact]
    public void Drik_is_a_signed_quarter_of_the_drishti_received()
    {
        // Jupiter (benefic) exactly opposite the Sun: drishti 60, a quarter added. Nothing else aspects the Sun.
        var chart = new Dictionary<string, double>(StringComparer.Ordinal)
        {
            ["Sun"] = 180.0, ["Jupiter"] = 0.0, ["Moon"] = 185.0, ["Mars"] = 190.0, ["Mercury"] = 175.0,
            ["Venus"] = 170.0, ["Saturn"] = 195.0
        };
        var sun = Shadbala.Compute(chart).Planets.Single(planet => planet.Planet == "Sun");
        var drik = sun.Components.Single(component => component.Component == "Drik");

        Assert.Equal(15.0 / Shadbala.VirupasPerRupa, drik.Rupas, 10);
        Assert.Contains("jupiter 15", drik.Basis);
        Assert.DoesNotContain("sun ", drik.Basis);
    }

    [Fact]
    public void Mercury_takes_the_nature_of_its_companions_and_the_moon_of_its_phase()
    {
        var chart = new Dictionary<string, double>(Chart, StringComparer.Ordinal)
        {
            ["Mercury"] = 15.0, ["Sun"] = 12.0, ["Moon"] = 100.0
        };
        Assert.False(ShadbalaDrishti.IsBenefic("Mercury", chart));   // with the Sun only
        Assert.True(ShadbalaDrishti.IsBenefic("Moon", chart));       // 88 degrees ahead of the Sun: waxing

        chart["Mercury"] = 135.0;                                    // alone in Leo
        Assert.True(ShadbalaDrishti.IsBenefic("Mercury", chart));

        chart["Moon"] = 300.0;                                       // 288 degrees ahead: waning
        Assert.False(ShadbalaDrishti.IsBenefic("Moon", chart));
    }

    [Fact]
    public void Natonnata_is_full_at_noon_for_day_planets_and_at_midnight_for_night_planets()
    {
        Assert.Equal(60.0, ShadbalaKala.Natonnata("Sun", 0.0), 10);
        Assert.Equal(0.0, ShadbalaKala.Natonnata("Moon", 0.0), 10);
        Assert.Equal(0.0, ShadbalaKala.Natonnata("Jupiter", 180.0), 10);
        Assert.Equal(60.0, ShadbalaKala.Natonnata("Saturn", -180.0), 10);
        Assert.Equal(30.0, ShadbalaKala.Natonnata("Venus", 90.0), 10);
        Assert.Equal(60.0, ShadbalaKala.Natonnata("Mercury", 77.0), 10);
    }

    [Fact]
    public void The_ahargana_weekday_lord_always_equals_the_civil_weekday_lord()
    {
        // BPHS's Creation ahargana (714,404,108,573 days to 1 Jan 1860, a Sunday) must agree with the calendar on every
        // day, or the year and month lords built on it would be wrong too.
        for (var date = new DateOnly(1800, 1, 1); date <= new DateOnly(2050, 12, 31); date = date.AddDays(97))
            Assert.Equal(ShadbalaKala.CivilWeekdayLord(date), ShadbalaKala.VaraLord(date));
    }

    [Fact]
    public void Horas_follow_the_chaldean_order_from_the_day_lord()
    {
        // 16 Oct 1918 was a Wednesday: Mercury, Moon, Saturn, Jupiter, Mars, Sun, Venus, Mercury, ...
        var day = new ShadbalaDay(new DateOnly(1918, 10, 16), 2421882.5, 2421883.0, 2421883.5);
        string[] expected = ["Mercury", "Moon", "Saturn", "Jupiter", "Mars", "Sun", "Venus", "Mercury", "Moon"];
        for (var hour = 0; hour < expected.Length; hour++)
            Assert.Equal(expected[hour], ShadbalaKala.HoraLord(day.SunriseJulianDayUt + ((hour + 0.5) / 24.0), day));
    }

    [Fact]
    public void Tribhaga_gives_each_third_to_its_owner_and_always_sixty_to_jupiter()
    {
        var day = new ShadbalaDay(new DateOnly(2000, 1, 1), 100.0, 100.6, 101.0);
        Assert.Equal(60.0, ShadbalaKala.Tribhaga("Mercury", 100.1, day));
        Assert.Equal(60.0, ShadbalaKala.Tribhaga("Sun", 100.3, day));
        Assert.Equal(60.0, ShadbalaKala.Tribhaga("Saturn", 100.5, day));
        Assert.Equal(60.0, ShadbalaKala.Tribhaga("Moon", 100.65, day));
        Assert.Equal(60.0, ShadbalaKala.Tribhaga("Venus", 100.75, day));
        Assert.Equal(60.0, ShadbalaKala.Tribhaga("Mars", 100.95, day));
        Assert.Equal(0.0, ShadbalaKala.Tribhaga("Sun", 100.95, day));
        Assert.Equal(60.0, ShadbalaKala.Tribhaga("Jupiter", 100.95, day));
    }

    [Fact]
    public void Ayana_is_thirty_at_the_equinox_and_mirrors_for_moon_and_saturn()
    {
        Assert.Equal(30.0, ShadbalaKala.Ayana("Sun", 0.0), 10);
        Assert.Equal(60.0, ShadbalaKala.Ayana("Sun", 90.0), 10);       // 24 deg north
        Assert.Equal(0.0, ShadbalaKala.Ayana("Moon", 90.0), 10);       // north subtracts for the Moon
        Assert.Equal(60.0, ShadbalaKala.Ayana("Saturn", 270.0), 10);   // south adds for Saturn
        Assert.Equal(60.0, ShadbalaKala.Ayana("Mercury", 270.0), 10);  // always adds for Mercury
    }

    [Fact]
    public void Chesta_is_near_sixty_for_a_superior_planet_at_mean_opposition_and_near_zero_at_conjunction()
    {
        // With the true planet on its mean place, the Seeghra kendra is the mean planet's elongation from the mean
        // Sun: about 180 degrees (60 virupas, retrograde) at a mean opposition and 0 at a mean conjunction (BPHS 27.24).
        double Elongation(double julianDay)
        {
            var centuries = (MyVedicStar.Astronomy.Coordinates.TimeScales.UtToTt(julianDay) - 2451545.0) / 36525.0;
            return PlanetaryDignity.AngularSeparation(
                KundaliEngine.Normalize(ShadbalaChesta.MeanLongitude("Earth", centuries) + 180.0),
                ShadbalaChesta.MeanLongitude("Mars", centuries));
        }
        double MeanMars(double julianDay) => ShadbalaChesta.MeanLongitude("Mars",
            (MyVedicStar.Astronomy.Coordinates.TimeScales.UtToTt(julianDay) - 2451545.0) / 36525.0);

        // One Martian synodic period (780 days) from J2000 contains one of each.
        var days = Enumerable.Range(0, 780).Select(day => 2451545.0 + day).ToArray();
        var opposition = days.MaxBy(Elongation);
        var conjunction = days.MinBy(Elongation);

        Assert.InRange(ShadbalaChesta.ForStarPlanet("Mars", MeanMars(opposition), opposition).Virupas, 59.5, 60.0);
        Assert.InRange(ShadbalaChesta.ForStarPlanet("Mars", MeanMars(conjunction), conjunction).Virupas, 0.0, 0.5);
    }

    [Fact]
    public void Mean_longitudes_match_meeus_at_j2000()
    {
        Assert.Equal(355.433, ShadbalaChesta.MeanLongitude("Mars", 0.0), 3);
        Assert.Equal(34.352, ShadbalaChesta.MeanLongitude("Jupiter", 0.0), 3);
        Assert.Equal(100.466, ShadbalaChesta.MeanLongitude("Earth", 0.0), 3);
    }

    [Fact]
    public void The_luminaries_chesta_is_ayana_for_the_sun_and_paksha_for_the_moon()
    {
        var chart = ShadbalaPublishedExampleTests.RamanChart();
        var result = Shadbala.Compute(chart);
        double Part(string planet, string component) => result.Planets.Single(p => p.Planet == planet).Components
            .Single(c => c.Component == component).Rupas * Shadbala.VirupasPerRupa;

        var kalaSun = ShadbalaKala.Parts("Sun", chart.LongitudeByPlanet, chart.Moment!, chart.Moment!.Day!);
        var kalaMoon = ShadbalaKala.Parts("Moon", chart.LongitudeByPlanet, chart.Moment!, chart.Moment!.Day!);
        Assert.Equal(kalaSun.Single(part => part.Name == "Ayana").Virupas, Part("Sun", "Chesta"), 10);
        Assert.Equal(kalaMoon.Single(part => part.Name == "Paksha").Virupas, Part("Moon", "Chesta"), 10);
    }

    [Fact]
    public void Two_star_planets_within_a_degree_are_at_war_and_only_they_are_partial()
    {
        var chart = ShadbalaPublishedExampleTests.RamanChart();
        var longitudes = new Dictionary<string, double>(chart.LongitudeByPlanet, StringComparer.Ordinal)
        {
            ["Venus"] = chart.LongitudeByPlanet["Saturn"] + 0.5
        };
        var result = Shadbala.Compute(chart with { LongitudeByPlanet = longitudes });

        Assert.False(result.IsComplete);
        Assert.Equal([Shadbala.SubParts.Yuddha], result.ComponentsWithheld);
        foreach (var planet in result.Planets)
            Assert.Equal(planet.Planet is "Venus" or "Saturn", planet.ComponentsWithheld.Contains(Shadbala.SubParts.Yuddha));
    }

    [Fact]
    public void The_luminaries_are_never_at_war()
    {
        var chart = ShadbalaPublishedExampleTests.RamanChart();
        var longitudes = new Dictionary<string, double>(chart.LongitudeByPlanet, StringComparer.Ordinal)
        {
            ["Moon"] = chart.LongitudeByPlanet["Mars"] + 0.2
        };
        Assert.True(Shadbala.Compute(chart with { LongitudeByPlanet = longitudes }).IsComplete);
    }

    private static Dictionary<string, double> With(string planet, double longitude, double? sunLongitude = null)
    {
        var chart = new Dictionary<string, double>(Chart, StringComparer.Ordinal)
        {
            [planet] = longitude
        };

        if (sunLongitude.HasValue)
            chart["Sun"] = sunLongitude.Value;

        return chart;
    }
}
