using Microsoft.Extensions.DependencyInjection;
using MyVedicStar.Astronomy.Calculation;
using MyVedicStar.Kundali.Calculation;
using MyVedicStar.VedicProfiles.Shared;
using Xunit;

namespace MyVedicStar.Kundali.Tests.Unit;

/// <summary>
/// Chart-details rules (basic details, Avakhada, friendship, karakas, avasthas) against their cited definitions and
/// published worked values.
/// </summary>
/// <remarks>
/// <para>References: Meeus, Astronomical Algorithms (2nd ed.) examples 12.a (JD 2446895.5, apparent sidereal time
/// 13h10m46.1351s) and 22.a (true obliquity 23 deg 26' 36.850"); USNO/NASA lunar phases (full moon 2024-04-23 23:49 UT,
/// new moon 2024-04-08 18:21 UT); BPHS (R. Santhanam) ch. 3.55-58, ch. 4, ch. 32.3-24 and its Chara karaka table for the
/// standard nativity, ch. 45.3-10.</para>
/// </remarks>
public sealed class KundaliDetailsCalculationTests
{
    private static readonly Lazy<ServiceProvider> Astronomy =
        new(() => new ServiceCollection().AddAstronomy().BuildServiceProvider());

    private static BirthDetails.Result? Details(DateOnly date, TimeOnly time, string zone, decimal latitude,
        decimal longitude)
    {
        var services = Astronomy.Value;
        return BirthDetails.For(new KundaliCalculationRequest(date, BirthTimeMode.Known, time, latitude, longitude, zone,
                "Lahiri"), services.GetRequiredService<IEphemeris>(), services.GetRequiredService<ISunEventCalculator>(),
            services.GetRequiredService<IAyanamsa>());
    }

    private static double Dms(int degrees, int minutes, double seconds) => degrees + (minutes / 60.0) + (seconds / 3600.0);

    // ---- Basic details -----------------------------------------------------------------------------------------

    [Fact]
    public void Astronomical_constants_reproduce_Meeus_examples_12a_and_22a()
    {
        // 1987 April 10, 0h UT at Greenwich.
        var result = Details(new DateOnly(1987, 4, 10), new TimeOnly(0, 0), "UTC", 0m, 0m)!;

        Assert.Equal(2446895.5, result.Astronomy.JulianDayUt, 6);
        // 13h10m46.1351s = 197.692230 deg; within 0.1 s of time.
        Assert.InRange(result.Astronomy.LocalSiderealTimeDegrees, 197.692230 - 0.0004, 197.692230 + 0.0004);
        // 23 deg 26' 36.850" (0h TD; the UT/TT difference moves it by far less than 0.1").
        Assert.InRange(result.Astronomy.TrueObliquityDegrees, Dms(23, 26, 36.85) - (0.5 / 3600),
            Dms(23, 26, 36.85) + (0.5 / 3600));
    }

    [Theory]
    [InlineData(22, 49, 15, "Purnima", "Shukla")]   // an hour before the 2024-04-23 23:49 UT full moon
    [InlineData(23, 59, 16, "Pratipada", "Krishna")] // ten minutes after it (the next day, 00:49 UT, also K1)
    public void The_tithi_turns_at_the_published_full_moon(int hour, int minute, int number, string tithi, string paksha)
    {
        var result = Details(new DateOnly(2024, 4, 23), new TimeOnly(hour, minute), "UTC", 0m, 0m)!;
        Assert.Equal(number, result.Panchang.TithiNumber);
        Assert.Equal(tithi, result.Panchang.Tithi);
        Assert.Equal(paksha, result.Panchang.Paksha);
    }

    [Theory]
    [InlineData(17, 21, 30, "Amavasya")]  // an hour before the 2024-04-08 18:21 UT new moon
    [InlineData(19, 21, 1, "Pratipada")]
    public void The_tithi_turns_at_the_published_new_moon(int hour, int minute, int number, string tithi)
    {
        var result = Details(new DateOnly(2024, 4, 8), new TimeOnly(hour, minute), "UTC", 0m, 0m)!;
        Assert.Equal(number, result.Panchang.TithiNumber);
        Assert.Equal(tithi, result.Panchang.Tithi);
    }

    [Theory]
    [InlineData(0.0, 1, "Kimstughna")]
    [InlineData(6.0, 2, "Bava")]
    [InlineData(48.0, 9, "Bava")]
    [InlineData(42.5, 8, "Vishti")]
    [InlineData(342.0, 58, "Shakuni")]
    [InlineData(348.0, 59, "Chatushpada")]
    [InlineData(359.9, 60, "Naga")]
    public void Karanas_follow_the_fixed_and_movable_cycle(double elongation, int number, string name)
    {
        Assert.Equal(number, BirthDetails.KaranaNumber(elongation));
        Assert.Equal(name, BirthDetails.KaranaName(number));
    }

    [Fact]
    public void Yogas_span_thirteen_degrees_twenty_minutes_of_the_sidereal_sum()
    {
        Assert.Equal(1, BirthDetails.YogaNumber(0));
        Assert.Equal(2, BirthDetails.YogaNumber(360.0 / 27));
        Assert.Equal(27, BirthDetails.YogaNumber(359.99));
        Assert.Equal(1, BirthDetails.YogaNumber(360.0));
    }

    [Fact]
    public void Ishtkaal_counts_ghatis_of_24_minutes_and_palas_of_24_seconds()
    {
        Assert.Equal((1, 0), BirthDetails.GhatiPala(24));
        Assert.Equal((2, 30), BirthDetails.GhatiPala(60));
        Assert.Equal((60, 0), BirthDetails.GhatiPala(1440));
        Assert.Equal((0, 0), BirthDetails.GhatiPala(0.3));
    }

    [Fact]
    public void A_birth_before_sunrise_belongs_to_the_previous_vara_and_lmt_is_four_minutes_a_degree()
    {
        // Synthetic: 04:00 IST at Delhi on Wednesday 10 April 2024, before sunrise - the vara is still Tuesday's.
        var result = Details(new DateOnly(2024, 4, 10), new TimeOnly(4, 0), "Asia/Kolkata", 28.6139m, 77.2090m)!;

        Assert.Equal(DayOfWeek.Wednesday, result.Time.CivilWeekday);
        Assert.Equal("Mangalavara", result.Panchang.Vara);
        Assert.Equal(330, result.Time.ZoneOffsetMinutes);
        Assert.Equal((77.2090 * 4) - 330, result.Time.LocalMeanTimeCorrectionMinutes, 6);
        Assert.Equal(new DateTime(2024, 4, 9, 22, 30, 0).AddMinutes(77.2090 * 4), result.Time.LocalMeanTime);

        // The ishtkaal runs from the previous day's sunrise: more than 21 hours, under 24.
        Assert.InRange(result.Panchang.IshtkaalGhati!.Value, 52, 59);
        Assert.InRange(result.Panchang.DayDurationMinutes!.Value, 12 * 60, 13 * 60);
    }

    [Fact]
    public void Raman_standard_horoscope_gives_shukla_ekadashi_ganda_vishti()
    {
        // B. V. Raman's standard horoscope (Graha and Bhava Balas): 16 Oct 1918, 14:22:16 IST = 08:52:16 UT,
        // 13N 77E35. His longitudes (Sun 180 53 55, Moon 311 17 19) put the elongation at 130.4 deg: the 11th tithi,
        // the 22nd karana (Vishti) and, with either ayanamsa, the 10th yoga (Ganda).
        var result = Details(new DateOnly(1918, 10, 16), new TimeOnly(8, 52, 16), "UTC", 13m, 77m + (35m / 60m))!;

        Assert.Equal(11, result.Panchang.TithiNumber);
        Assert.Equal("Ekadashi", result.Panchang.Tithi);
        Assert.Equal("Shukla", result.Panchang.Paksha);
        Assert.Equal("Vishti", result.Panchang.Karana);
        Assert.Equal("Ganda", result.Panchang.Yoga);
        Assert.Equal("Budhavara", result.Panchang.Vara);
    }

    [Fact]
    public void Inexact_birth_time_has_no_birth_moment()
    {
        var services = Astronomy.Value;
        Assert.Null(BirthDetails.For(new KundaliCalculationRequest(new DateOnly(2000, 1, 1), BirthTimeMode.Unknown,
                null, 0m, 0m, "UTC", "Lahiri"), services.GetRequiredService<IEphemeris>(),
            services.GetRequiredService<ISunEventCalculator>(), services.GetRequiredService<IAyanamsa>()));
    }

    // ---- Avakhada ----------------------------------------------------------------------------------------------

    [Theory]
    [InlineData(0.0, "Ashwini", 1, "Ketu")]
    [InlineData(3.34, "Ashwini", 2, "Ketu")]
    [InlineData(13.34, "Bharani", 1, "Venus")]
    [InlineData(120.5, "Magha", 1, "Ketu")]
    [InlineData(359.9, "Revati", 4, "Mercury")]
    public void Nakshatra_pada_and_vimshottari_lord(double longitude, string name, int pada, string lord)
    {
        var position = Avakhada.NakshatraOf(longitude);
        Assert.Equal(name, position.Name);
        Assert.Equal(pada, position.Pada);
        Assert.Equal(lord, position.Lord);
    }

    [Fact]
    public void Varna_and_tatva_follow_bphs_chapter_4()
    {
        // BPHS 4: Aries/Leo/Sagittarius royal, Taurus/Virgo business, Cancer/Scorpio Brahmin, Libra/Aquarius Sudra.
        string[] expectedVarna =
        [
            "Kshatriya", "Vaishya", "Shudra", "Brahmin", "Kshatriya", "Vaishya", "Shudra", "Brahmin", "Kshatriya",
            "Vaishya", "Shudra", "Brahmin"
        ];
        string[] expectedTatva = ["Fire", "Earth", "Air", "Water"];
        for (var sign = 0; sign < 12; sign++)
        {
            Assert.Equal(expectedVarna[sign], Avakhada.VarnaOf(sign));
            Assert.Equal(expectedTatva[sign % 4], Avakhada.TatvaOf(sign));
        }
    }

    [Theory]
    [InlineData(5.0, "Chatushpada")]    // Aries quadruped
    [InlineData(95.0, "Jalachara")]     // Cancer aquatic (koota classes, Muhurta Chintamani Vivaha 23)
    [InlineData(125.0, "Vanachara")]    // Leo, the lion the verse singles out
    [InlineData(215.0, "Keeta")]        // Scorpio
    [InlineData(305.0, "Manava")]       // Aquarius human
    [InlineData(245.0, "Manava")]       // Sagittarius first half biped
    [InlineData(260.0, "Chatushpada")]  // Sagittarius second half quadruped
    [InlineData(275.0, "Chatushpada")]  // Capricorn first half quadruped
    [InlineData(290.0, "Jalachara")]    // Capricorn second half aquatic
    [InlineData(345.0, "Jalachara")]    // Pisces footless
    public void Vashya_follows_the_sign_form_with_the_half_sign_rule(double longitude, string vashya) =>
        Assert.Equal(vashya, Avakhada.VashyaOf(longitude));

    [Fact]
    public void Avakhada_reads_yoni_gana_nadi_from_the_ashtakoota_tables_and_both_sun_frames()
    {
        // Moon 0.5 deg Ashwini: Horse, Deva, Adi.
        var result = Avakhada.Compute(0.5, 15.0, 39.0, null);
        Assert.Equal(("Horse", "Deva", "Adi"), (result.Yoni, result.Gana, result.Nadi));
        Assert.Equal(0, result.SunSignSidereal);
        Assert.Equal(1, result.SunSignTropical);
        Assert.Null(result.LagnaSign);
        Assert.Equal("Mars", result.MoonSignLord);
    }

    // ---- Friendship --------------------------------------------------------------------------------------------

    [Fact]
    public void Temporal_friends_are_the_2nd_3rd_4th_10th_11th_and_12th()
    {
        int[] friendly = [2, 3, 4, 10, 11, 12];
        for (var house = 1; house <= 12; house++)
            Assert.Equal(friendly.Contains(house) ? 1 : -1, GrahaFriendship.Temporal(0, house - 1));
    }

    [Fact]
    public void Compound_relationship_is_natural_plus_temporal()
    {
        // All in Aries except Moon in Taurus (2nd from Sun): Sun-Moon natural friend + temporal friend = great friend.
        var signs = GrahaFriendship.Grahas.ToDictionary(graha => graha, _ => 0, StringComparer.Ordinal);
        signs["Moon"] = 1;
        var relations = GrahaFriendship.Compute(signs);

        Assert.Equal(42, relations.Count);
        var sunMoon = relations.Single(r => r.From == "Sun" && r.To == "Moon");
        Assert.Equal((1, 1, 2), (sunMoon.Natural, sunMoon.Temporal!.Value, sunMoon.Compound!.Value));
        Assert.Equal("great-friend", GrahaFriendship.CompoundLabel(sunMoon.Compound.Value));

        // Moon sees the Sun in the 12th: friend + friend.
        var moonSun = relations.Single(r => r.From == "Moon" && r.To == "Sun");
        Assert.Equal(2, moonSun.Compound);

        // Sun and Saturn in the same sign (1st): natural enemy + temporal enemy = great enemy.
        var sunSaturn = relations.Single(r => r.From == "Sun" && r.To == "Saturn");
        Assert.Equal(-2, sunSaturn.Compound);

        // Without positions only the natural relationship exists.
        Assert.All(GrahaFriendship.Compute(null), r => Assert.Null(r.Compound));
    }

    // ---- Karakas -----------------------------------------------------------------------------------------------

    /// <summary>Santhanam's standard nativity (BPHS ch. 32 notes): degrees within the sign as tabulated, Rahu's being
    /// the 22 22 54 he has left to travel, so his own degrees are 7 37 06. Signs are arbitrary: only degrees rank.</summary>
    private static Dictionary<string, double> StandardNativity() => new(StringComparer.Ordinal)
    {
        ["Moon"] = Dms(27, 35, 46), ["Venus"] = 30 + Dms(27, 17, 50), ["Jupiter"] = 60 + Dms(26, 7, 13),
        ["Rahu"] = 90 + Dms(7, 37, 6), ["Mercury"] = 120 + Dms(14, 54, 13), ["Sun"] = 150 + Dms(7, 12, 18),
        ["Mars"] = 180 + Dms(6, 15, 46), ["Saturn"] = 210 + Dms(3, 9, 41),
    };

    [Fact]
    public void Eight_karakas_reproduce_santhanams_table_for_the_standard_nativity()
    {
        var karakas = JaiminiKarakas.Chara(StandardNativity(), JaiminiKarakas.EightKarakaScheme)!;
        Assert.Equal(["Moon", "Venus", "Jupiter", "Rahu", "Mercury", "Sun", "Mars", "Saturn"],
            karakas.Select(k => k.Graha));
        Assert.Equal(["atma", "amatya", "bhratru", "matru", "pitru", "putra", "gnati", "dara"],
            karakas.Select(k => k.Role));
        Assert.Equal(Dms(22, 22, 54), karakas[3].DegreesInSign, 4);
    }

    [Fact]
    public void Seven_karakas_drop_rahu_and_merge_matru_with_putra()
    {
        var karakas = JaiminiKarakas.Chara(StandardNativity(), JaiminiKarakas.SevenKarakaScheme)!;
        Assert.Equal(["Moon", "Venus", "Jupiter", "Mercury", "Sun", "Mars", "Saturn"], karakas.Select(k => k.Graha));
        Assert.Equal(["atma", "amatya", "bhratru", "matru", "pitru", "gnati", "dara"], karakas.Select(k => k.Role));
        Assert.DoesNotContain(karakas, k => k.TiedWithPrevious);
    }

    [Fact]
    public void Identical_degrees_to_the_second_are_flagged_and_a_missing_graha_withholds_the_scheme()
    {
        var longitudes = StandardNativity();
        longitudes["Venus"] = 30 + Dms(27, 35, 46.2);
        var karakas = JaiminiKarakas.Chara(longitudes, JaiminiKarakas.SevenKarakaScheme)!;
        Assert.True(karakas[1].TiedWithPrevious);

        longitudes.Remove("Saturn");
        Assert.Null(JaiminiKarakas.Chara(longitudes, JaiminiKarakas.SevenKarakaScheme));
        Assert.Throws<ArgumentOutOfRangeException>(() => JaiminiKarakas.Chara(longitudes, "jaimini-9"));
    }

    // ---- Avasthas ----------------------------------------------------------------------------------------------

    [Theory]
    [InlineData(2.0, "bala")]       // Aries (odd) 0-6
    [InlineData(14.0, "yuva")]      // Aries 12-18
    [InlineData(29.0, "mrita")]     // Aries 24-30
    [InlineData(32.0, "mrita")]     // Taurus (even) reversed: 0-6 dead
    [InlineData(59.0, "bala")]      // Taurus 24-30 infant
    public void Baladi_runs_six_degrees_forward_in_odd_and_backward_in_even_signs(double longitude, string state) =>
        Assert.Equal(state, GrahaAvasthas.Baladi(longitude));

    [Fact]
    public void Jagradadi_and_deeptadi_follow_bphs_45()
    {
        // Sun exalted in Aries; Moon own in Cancer; Mars in Sun's Leo with the Sun 9th from it (temporal enemy):
        // natural friend + temporal enemy = neutral, so Deena; Saturn debilitated in Aries with the Sun.
        var longitudes = new Dictionary<string, double>(StringComparer.Ordinal)
        {
            ["Sun"] = 10.0, ["Moon"] = 95.0, ["Mars"] = 125.0, ["Mercury"] = 40.0, ["Jupiter"] = 250.0,
            ["Venus"] = 200.0, ["Saturn"] = 20.0,
        };
        var states = GrahaAvasthas.Compute(longitudes, new Dictionary<string, bool>())
            .ToDictionary(state => state.Graha, StringComparer.Ordinal);

        Assert.Equal(("jagrat", "deepta"), (states["Sun"].Jagradadi, states["Sun"].Deeptadi));
        Assert.Equal(("jagrat", "swastha"), (states["Moon"].Jagradadi, states["Moon"].Deeptadi));
        Assert.Equal(("swapna", "deena"), (states["Mars"].Jagradadi, states["Mars"].Deeptadi));
        Assert.Equal("sushupti", states["Saturn"].Jagradadi);
        Assert.Contains("vikala", states["Saturn"].DeeptadiOverlays);   // with the Sun, a natural malefic
        Assert.Contains("kopa", states["Saturn"].DeeptadiOverlays);     // 10 deg from the Sun, inside 15
        Assert.Empty(states["Jupiter"].DeeptadiOverlays);
    }
}
