using System.Security.Claims;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using MyVedicStar.API.Contracts;
using MyVedicStar.Astronomy.Calculation;
using MyVedicStar.Kundali.Business;
using MyVedicStar.Kundali.Calculation;
using MyVedicStar.Kundali.Shared;
using MyVedicStar.Shared.Exceptions;
using MyVedicStar.VedicProfiles.Shared;
using NSubstitute;
using Xunit;

namespace MyVedicStar.Kundali.Tests.Unit;

/// <summary>
/// The five chart-details sections through the real facade: withheld states, scheme validation, and the serialised
/// payloads parsed by the UI's own zod schemas (kundali-details.ts).
/// </summary>
public sealed class KundaliDetailsSectionTests
{
    private static readonly JsonSerializerOptions ApiJson = new() { PropertyNamingPolicy = JsonNamingPolicy.CamelCase };
    private static readonly CancellationToken Token = CancellationToken.None;

    private readonly ClaimsPrincipal user = new(new ClaimsIdentity([], "test"));
    private readonly Guid profileId = Guid.NewGuid();
    private readonly IKundaliProfileReader profiles = Substitute.For<IKundaliProfileReader>();
    private readonly IKundaliAstronomyMetadataReader metadata = Substitute.For<IKundaliAstronomyMetadataReader>();
    private readonly IKundaliCalculationEngine engine = Substitute.For<IKundaliCalculationEngine>();

    // A synthetic chart (not a person's): sidereal longitudes in degrees.
    private static readonly Dictionary<string, double> Longitudes = new(StringComparer.Ordinal)
    {
        ["Sun"] = 357.2, ["Moon"] = 101.5, ["Mars"] = 290.4, ["Mercury"] = 340.1, ["Jupiter"] = 95.6,
        ["Venus"] = 12.9, ["Saturn"] = 200.3, ["Rahu"] = 150.8, ["Ketu"] = 330.8,
    };

    public KundaliDetailsSectionTests()
    {
        metadata.GetAsync(user, Token).Returns(new KundaliAstronomyMetadata("analytical", "analytical", "Lahiri",
            "WholeSign", "Mean", "Sidereal"));
        Profile(BirthTimeMode.Known, new TimeOnly(10, 30));
        engine.Calculate(Arg.Any<KundaliEngineInput>()).Returns(new KundaliEngineResult(Longitudes["Sun"],
            Longitudes["Moon"], 11, 3, null, null, null, [],
            Longitudes.Select(pair => new KundaliEngineGrahaPosition(pair.Key, pair.Value,
                KundaliSigns.NameOf((int)(pair.Value / 30)), null, pair.Key is "Rahu" or "Ketu")).ToArray(),
            SiderealAscendantLongitude: 45.0));
    }

    private void Profile(BirthTimeMode mode, TimeOnly? time) =>
        profiles.GetDisplayAsync(user, profileId, Token).Returns(new KundaliProfileDisplay("Synthetic",
            new DateOnly(2000, 3, 21), mode, time, time, time, "Synthetic place", 17.385m, 78.4867m, "Asia/Kolkata"));

    private IKundaliDetailsFacade Facade() =>
        KundaliTestProvider.Create().With(profiles).With(metadata).With(engine)
            .With(Substitute.For<IKundaliRepository>()).With(Substitute.For<IKundaliResultCache>())
            .With<IKundaliDetailsRules>(new RealDetailsRules())
            .Build().CreateScope().ServiceProvider.GetRequiredService<IKundaliDetailsFacade>();

    [Fact]
    public async Task Every_section_serialises_to_what_the_UI_schema_accepts()
    {
        var facade = Facade();
        Assert(await facade.GetBasicDetailsAsync(user, profileId, Token), KundaliBasicDetailsResponse.From,
            "kundaliBasicDetailsSchema", "basic-details");
        Assert(await facade.GetAvakhadaAsync(user, profileId, Token), KundaliAvakhadaResponse.From,
            "kundaliAvakhadaSchema", "avakhada");
        Assert(await facade.GetFriendshipAsync(user, profileId, Token), KundaliFriendshipResponse.From,
            "kundaliFriendshipSchema", "friendship");
        Assert(await facade.GetKarakasAsync(user, profileId, "bphs-8", Token), KundaliKarakasResponse.From,
            "kundaliKarakasSchema", "karakas");
        Assert(await facade.GetAvasthasAsync(user, profileId, Token), KundaliAvasthasResponse.From,
            "kundaliAvasthasSchema", "avasthas");
    }

    [Fact]
    public async Task An_unknown_birth_time_withholds_every_time_dependent_value_and_the_UI_still_parses_it()
    {
        Profile(BirthTimeMode.Unknown, null);
        engine.Calculate(Arg.Any<KundaliEngineInput>()).Returns(new KundaliEngineResult(null, null, null, null, null,
            null, null, [new KundaliEngineGap("Ascendant", "requires-exact-birth-time")]));
        var facade = Facade();

        var basic = await facade.GetBasicDetailsAsync(user, profileId, Token);
        Xunit.Assert.Null(basic.Panchang);
        Xunit.Assert.Contains(basic.Unsupported, u => u is { Path: "Panchang", Reason: "birth-time-unknown" });
        Xunit.Assert.Equal("Tuesday", basic.Birth.CivilWeekday);
        Assert(basic, KundaliBasicDetailsResponse.From, "kundaliBasicDetailsSchema", "basic-details-unknown");

        var avakhada = await facade.GetAvakhadaAsync(user, profileId, Token);
        Xunit.Assert.Null(avakhada.Avakhada);
        Assert(avakhada, KundaliAvakhadaResponse.From, "kundaliAvakhadaSchema", "avakhada-unknown");

        var karakas = await facade.GetKarakasAsync(user, profileId, null, Token);
        Xunit.Assert.Empty(karakas.Chara);
        Xunit.Assert.Equal(7, karakas.Sthira.Count);
        Assert(karakas, KundaliKarakasResponse.From, "kundaliKarakasSchema", "karakas-unknown");

        var friendship = await facade.GetFriendshipAsync(user, profileId, Token);
        Xunit.Assert.All(friendship.Relations, r => Xunit.Assert.Null(r.Compound));
        Assert(friendship, KundaliFriendshipResponse.From, "kundaliFriendshipSchema", "friendship-unknown");
    }

    [Fact]
    public async Task Avakhada_names_every_attribute_without_a_cited_source()
    {
        var section = await Facade().GetAvakhadaAsync(user, profileId, Token);
        Xunit.Assert.NotNull(section.Avakhada);
        Xunit.Assert.Equal(["paya", "yunja", "namakshar", "favourablePoints", "ghatak"],
            section.Unsupported.Select(u => u.Path));
        Xunit.Assert.All(section.Unsupported, u => Xunit.Assert.Equal("no-cited-source", u.Reason));
        Xunit.Assert.Equal("Taurus", section.Avakhada!.Lagna);
        Xunit.Assert.Equal("Pisces", section.Avakhada.SunSignSidereal);
    }

    [Fact]
    public async Task An_unknown_karaka_scheme_is_a_validation_error_and_the_default_is_seven()
    {
        var facade = Facade();
        await Xunit.Assert.ThrowsAsync<ValidationException>(() =>
            facade.GetKarakasAsync(user, profileId, "jaimini-9", Token));
        var section = await facade.GetKarakasAsync(user, profileId, null, Token);
        Xunit.Assert.Equal("bphs-7", section.Scheme);
        Xunit.Assert.Equal(7, section.Chara.Count);
    }

    [Fact]
    public async Task A_foreign_profile_is_not_found()
    {
        await Xunit.Assert.ThrowsAsync<ResourceNotFoundException>(() =>
            Facade().GetAvasthasAsync(user, Guid.NewGuid(), Token));
    }

    private static void Assert<TSection, TResponse>(TSection section, Func<TSection, TResponse> map, string schema,
        string label) =>
        UiContractConformanceTests.AssertUiSchemaAccepts("kundali-details.ts", schema,
            JsonSerializer.Serialize(map(section), ApiJson), label);
}

/// <summary>The production composition of the details rules (the Integration adapter's, which this project does not
/// reference), over real astronomy services.</summary>
internal sealed class RealDetailsRules : IKundaliDetailsRules
{
    private static readonly Lazy<ServiceProvider> Astronomy =
        new(() => new ServiceCollection().AddAstronomy().BuildServiceProvider());

    public string BasicDetailsVersion => BirthDetails.RulesVersion;
    public string AvakhadaVersion => Calculation.Avakhada.RulesVersion;
    public string FriendshipVersion => GrahaFriendship.RulesVersion;
    public string KarakasVersion => JaiminiKarakas.RulesVersion;
    public string AvasthasVersion => GrahaAvasthas.RulesVersion;
    public IReadOnlyList<string> KarakaSchemes => JaiminiKarakas.Schemes;
    public IReadOnlyList<string> WithheldAvakhadaAttributes => Calculation.Avakhada.WithheldAttributes;
    public IReadOnlyList<string> FriendshipGrahas => GrahaFriendship.Grahas;

    public IReadOnlyList<KundaliSthiraKaraka> SthiraKarakas =>
        JaiminiKarakas.Sthira.Select(k => new KundaliSthiraKaraka(k.Graha, k.Signifies, k.Note)).ToArray();

    public string CivilWeekday(DateOnly date) => date.DayOfWeek.ToString();

    public KundaliBirthMoment? BirthMoment(KundaliEngineInput input)
    {
        var services = Astronomy.Value;
        var r = BirthDetails.For(new KundaliCalculationRequest(input.BirthDate, input.BirthTimeMode, input.BirthTime,
                input.Latitude, input.Longitude, input.TimezoneId, input.Ayanamsa),
            services.GetRequiredService<IEphemeris>(), services.GetRequiredService<ISunEventCalculator>(),
            services.GetRequiredService<IAyanamsa>());
        if (r is null)
            return null;
        var p = r.Panchang;
        return new KundaliBirthMoment(r.Time.Utc, r.Time.ZoneOffsetMinutes, r.Time.LocalMeanTimeCorrectionMinutes,
            r.Time.LocalMeanTime, new KundaliBirthPanchang(p.TithiNumber, p.Tithi, p.Paksha, p.TithiElapsed,
                p.YogaNumber, p.Yoga, p.KaranaNumber, p.Karana, p.Vara, p.Sunrise, p.Sunset, p.DayDurationMinutes,
                p.IshtkaalGhati, p.IshtkaalPala, BirthDetails.SunriseConvention),
            r.Astronomy.AyanamsaDegrees, r.Astronomy.JulianDayUt, r.Astronomy.TrueObliquityDegrees,
            r.Astronomy.LocalSiderealTimeDegrees, r.Astronomy.SunTropicalLongitude);
    }

    public KundaliAvakhada Avakhada(double moonSidereal, double sunSidereal, double sunTropical,
        double? ascendantSidereal)
    {
        var r = Calculation.Avakhada.Compute(moonSidereal, sunSidereal, sunTropical, ascendantSidereal);
        return new KundaliAvakhada(r.Varna, r.Vashya, r.Yoni, r.Gana, r.Nadi, r.Tatva, KundaliSigns.NameOf(r.MoonSign),
            r.MoonSignLord, r.Nakshatra.Name, r.Nakshatra.Pada, r.Nakshatra.Lord,
            r.LagnaSign is { } lagna ? KundaliSigns.NameOf(lagna) : null, r.LagnaLord,
            KundaliSigns.NameOf(r.SunSignSidereal), KundaliSigns.NameOf(r.SunSignTropical));
    }

    public IReadOnlyList<KundaliGrahaRelation> Friendship(IReadOnlyDictionary<string, int>? signByGraha) =>
        GrahaFriendship.Compute(signByGraha).Select(r => new KundaliGrahaRelation(r.From, r.To,
            GrahaFriendship.NaturalLabel(r.Natural),
            r.Temporal is { } t ? GrahaFriendship.TemporalLabel(t) : null,
            r.Compound is { } c ? GrahaFriendship.CompoundLabel(c) : null)).ToArray();

    public IReadOnlyList<KundaliCharaKaraka>? CharaKarakas(IReadOnlyDictionary<string, double> longitudes,
        string scheme) =>
        JaiminiKarakas.Chara(longitudes, scheme)?
            .Select(k => new KundaliCharaKaraka(k.Role, k.Graha, k.DegreesInSign, k.TiedWithPrevious)).ToArray();

    public IReadOnlyList<KundaliGrahaAvastha> Avasthas(IReadOnlyDictionary<string, double> longitudes,
        IReadOnlyDictionary<string, bool> retrograde) =>
        GrahaAvasthas.Compute(longitudes, retrograde)
            .Select(s => new KundaliGrahaAvastha(s.Graha, s.Baladi, s.Jagradadi, s.Deeptadi, s.DeeptadiOverlays))
            .ToArray();
}
