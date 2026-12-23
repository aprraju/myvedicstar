using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using MyVedicStar.Astronomy.Calculation;
using MyVedicStar.Kundali.Business;
using MyVedicStar.Kundali.Calculation;
using MyVedicStar.Kundali.Shared;

namespace MyVedicStar.Kundali.Integration;

/// <summary>Adapts the pure chart-details rules (BirthDetails, Avakhada, GrahaFriendship, JaiminiKarakas,
/// GrahaAvasthas) to the business port. No decisions of its own: vocabulary mapping only. The astronomy ports are the
/// host's, so the birth moment is framed by the same provider that placed the planets.</summary>
internal sealed class KundaliDetailsRulesAdapter(IEphemeris ephemeris, ISunEventCalculator sunEvents,
    IAyanamsa ayanamsa) : IKundaliDetailsRules
{
    public string BasicDetailsVersion => BirthDetails.RulesVersion;

    public string AvakhadaVersion => Calculation.Avakhada.RulesVersion;

    public string FriendshipVersion => GrahaFriendship.RulesVersion;

    public string KarakasVersion => JaiminiKarakas.RulesVersion;

    public string AvasthasVersion => GrahaAvasthas.RulesVersion;

    public IReadOnlyList<string> KarakaSchemes => JaiminiKarakas.Schemes;

    public IReadOnlyList<string> FriendshipGrahas => GrahaFriendship.Grahas;

    public IReadOnlyList<KundaliSthiraKaraka> SthiraKarakas { get; } = JaiminiKarakas.Sthira
        .Select(karaka => new KundaliSthiraKaraka(karaka.Graha, karaka.Signifies, karaka.Note))
        .ToArray();

    public string CivilWeekday(DateOnly date) => date.DayOfWeek.ToString();

    public KundaliBirthMoment? BirthMoment(KundaliEngineInput input)
    {
        ArgumentNullException.ThrowIfNull(input);
        var result = BirthDetails.For(new KundaliCalculationRequest(input.BirthDate, input.BirthTimeMode,
                input.BirthTime, input.Latitude, input.Longitude, input.TimezoneId, input.Ayanamsa),
            ephemeris, sunEvents, KundaliAyanamsas.Resolve(ayanamsa, input.Ayanamsa));
        if (result is null)
            return null;

        var p = result.Panchang;
        var panchang = new KundaliBirthPanchang(p.TithiNumber, p.Tithi, p.Paksha, Math.Round(p.TithiElapsed, 4),
            p.YogaNumber, p.Yoga, p.KaranaNumber, p.Karana, p.Vara, p.Sunrise, p.Sunset,
            p.DayDurationMinutes is { } minutes ? Math.Round(minutes, 2) : null, p.IshtkaalGhati, p.IshtkaalPala,
            BirthDetails.SunriseConvention);
        var a = result.Astronomy;
        return new KundaliBirthMoment(result.Time.Utc, result.Time.ZoneOffsetMinutes,
            Math.Round(result.Time.LocalMeanTimeCorrectionMinutes, 4), result.Time.LocalMeanTime, panchang,
            a.AyanamsaDegrees, a.JulianDayUt, a.TrueObliquityDegrees, a.LocalSiderealTimeDegrees,
            a.SunTropicalLongitude);
    }

    public KundaliAvakhada Avakhada(double moonSidereal, double sunSidereal, double sunTropical,
        double? ascendantSidereal)
    {
        var r = Calculation.Avakhada.Compute(moonSidereal, sunSidereal, sunTropical, ascendantSidereal);
        var g = r.Ghatak;
        var f = r.Favourable;
        return new KundaliAvakhada(r.Varna, r.Vashya, r.Yoni, r.Gana, r.Nadi, r.Tatva, KundaliSigns.NameOf(r.MoonSign),
            r.MoonSignLord, r.Nakshatra.Name, r.Nakshatra.Pada, r.Nakshatra.Lord,
            r.LagnaSign is { } lagna ? KundaliSigns.NameOf(lagna) : null, r.LagnaLord,
            KundaliSigns.NameOf(r.SunSignSidereal), KundaliSigns.NameOf(r.SunSignTropical),
            r.Paya is { } paya ? new KundaliAvakhadaClass(paya, AvakhadaTables.PayaHouseConvention) : null,
            new KundaliAvakhadaClass(r.PayaByNakshatra, AvakhadaTables.PayaNakshatraConvention),
            new KundaliAvakhadaClass(r.Yunja, AvakhadaTables.YunjaConvention),
            new KundaliNamakshar(r.Namakshar.Latin, r.Namakshar.Devanagari, AvakhadaTables.NamaksharConvention),
            new KundaliFavourablePoints(f.Lord, f.Weekday.ToString(), f.Number, f.Colour, f.Gem, f.Direction, f.Deity,
                FavourablePoints.Convention),
            new KundaliGhatak(g.Month, g.TithiGroup, g.Tithis, g.Weekday.ToString(), g.Nakshatra, g.Yoga, g.Karana,
                g.Prahar, KundaliSigns.NameOf(g.MoonSignMale), KundaliSigns.NameOf(g.MoonSignFemale),
                KundaliSigns.NameOf(g.LagnaSameSex), KundaliSigns.NameOf(g.LagnaOppositeSex), GhatakChakra.Convention));
    }

    public IReadOnlyList<KundaliGrahaRelation> Friendship(IReadOnlyDictionary<string, int>? signByGraha) =>
        GrahaFriendship.Compute(signByGraha)
            .Select(relation => new KundaliGrahaRelation(relation.From, relation.To,
                GrahaFriendship.NaturalLabel(relation.Natural),
                relation.Temporal is { } temporal ? GrahaFriendship.TemporalLabel(temporal) : null,
                relation.Compound is { } compound ? GrahaFriendship.CompoundLabel(compound) : null))
            .ToArray();

    public IReadOnlyList<KundaliCharaKaraka>? CharaKarakas(IReadOnlyDictionary<string, double> longitudes,
        string scheme) =>
        JaiminiKarakas.Chara(longitudes, scheme)?
            .Select(karaka => new KundaliCharaKaraka(karaka.Role, karaka.Graha,
                Math.Round(karaka.DegreesInSign, 6), karaka.TiedWithPrevious))
            .ToArray();

    public IReadOnlyList<KundaliGrahaAvastha> Avasthas(IReadOnlyDictionary<string, double> longitudes,
        IReadOnlyDictionary<string, bool> retrograde) =>
        GrahaAvasthas.Compute(longitudes, retrograde)
            .Select(state => new KundaliGrahaAvastha(state.Graha, state.Baladi, state.Jagradadi, state.Deeptadi,
                state.DeeptadiOverlays))
            .ToArray();
}

public static class KundaliDetailsRulesRegistration
{
    /// <summary>Registers the real chart-details rules. Needs the astronomy services (AddAstronomy).</summary>
    public static IServiceCollection AddKundaliDetailsRules(this IServiceCollection services)
    {
        services.Replace(ServiceDescriptor.Scoped<IKundaliDetailsRules, KundaliDetailsRulesAdapter>());
        return services;
    }
}
