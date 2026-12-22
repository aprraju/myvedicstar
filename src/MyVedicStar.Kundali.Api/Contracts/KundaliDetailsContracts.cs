using KShared = MyVedicStar.Kundali.Shared;

namespace MyVedicStar.API.Contracts;

/// <summary>Basic details: birth data, the Panchang at birth and the astronomical constants. <c>panchang</c> and
/// <c>astronomy</c> are null without an exact birth time, and each absence is named in <c>unsupported</c>.</summary>
public sealed record KundaliBasicDetailsResponse(
    string RulesVersion,
    KundaliBirthDataResponse Birth,
    KundaliBirthPanchangResponse? Panchang,
    KundaliAstronomicalDataResponse? Astronomy,
    IReadOnlyList<KundaliUnsupportedResponse> Unsupported)
{
    public static KundaliBasicDetailsResponse From(KShared.KundaliBasicDetailsSection value) => new(
        value.RulesVersion,
        KundaliBirthDataResponse.From(value.Birth),
        value.Panchang is null ? null : KundaliBirthPanchangResponse.From(value.Panchang),
        value.Astronomy is null ? null : KundaliAstronomicalDataResponse.From(value.Astronomy),
        value.Unsupported.Select(KundaliUnsupportedResponse.From).ToArray());
}

/// <summary>Birth inputs and derived times. <c>localMeanTimeCorrectionMinutes</c> is local mean time minus civil time
/// (4 minutes per degree of longitude, less the zone offset); <c>localMeanTime</c> is a wall clock, no offset.</summary>
public sealed record KundaliBirthDataResponse(
    DateOnly Date,
    TimeOnly? Time,
    string BirthTimeMode,
    string CivilWeekday,
    string Place,
    decimal Latitude,
    decimal Longitude,
    string TimezoneId,
    DateTimeOffset? Utc,
    int? ZoneOffsetMinutes,
    double? LocalMeanTimeCorrectionMinutes,
    DateTime? LocalMeanTime)
{
    public static KundaliBirthDataResponse From(KShared.KundaliBirthData value) => new(value.Date, value.Time,
        value.BirthTimeMode, value.CivilWeekday, value.Place, value.Latitude, value.Longitude, value.TimezoneId,
        value.Utc, value.ZoneOffsetMinutes, value.LocalMeanTimeCorrectionMinutes, value.LocalMeanTime);
}

/// <summary>The Panchang at the birth moment. Ishtkaal is the time from sunrise to birth in ghati (24 min) and pala
/// (24 s). Sunrise-based fields are null where the Sun does not rise.</summary>
public sealed record KundaliBirthPanchangResponse(
    int TithiNumber,
    string Tithi,
    string Paksha,
    double TithiElapsed,
    int YogaNumber,
    string Yoga,
    int KaranaNumber,
    string Karana,
    string? Vara,
    DateTimeOffset? Sunrise,
    DateTimeOffset? Sunset,
    double? DayDurationMinutes,
    int? IshtkaalGhati,
    int? IshtkaalPala,
    string SunriseConvention)
{
    public static KundaliBirthPanchangResponse From(KShared.KundaliBirthPanchang value) => new(value.TithiNumber,
        value.Tithi, value.Paksha, value.TithiElapsed, value.YogaNumber, value.Yoga, value.KaranaNumber, value.Karana,
        value.Vara, value.Sunrise, value.Sunset, value.DayDurationMinutes, value.IshtkaalGhati, value.IshtkaalPala,
        value.SunriseConvention);
}

/// <summary>Astronomical constants of the birth moment. Angles in decimal degrees.</summary>
public sealed record KundaliAstronomicalDataResponse(
    string Ayanamsa,
    double AyanamsaDegrees,
    double JulianDayUt,
    double TrueObliquityDegrees,
    double LocalSiderealTimeDegrees)
{
    public static KundaliAstronomicalDataResponse From(KShared.KundaliAstronomicalData value) => new(value.Ayanamsa,
        value.AyanamsaDegrees, value.JulianDayUt, value.TrueObliquityDegrees, value.LocalSiderealTimeDegrees);
}

/// <summary>The Avakhada chakra with Paya, Yunja, the name syllable, favourable points and the Ghatak table. Null
/// without the Moon. Each table-dependent value carries the <c>convention</c> it was read by.</summary>
public sealed record KundaliAvakhadaResponse(
    string RulesVersion,
    KundaliAvakhadaTableResponse? Avakhada,
    IReadOnlyList<KundaliUnsupportedResponse> Unsupported)
{
    public static KundaliAvakhadaResponse From(KShared.KundaliAvakhadaSection value) => new(value.RulesVersion,
        value.Avakhada is null ? null : KundaliAvakhadaTableResponse.From(value.Avakhada),
        value.Unsupported.Select(KundaliUnsupportedResponse.From).ToArray());
}

/// <summary>The Avakhada attributes. <c>lagna</c>/<c>lagnaLord</c>/<c>paya</c> are null when the ascendant is
/// withheld (and named in <c>unsupported</c>).</summary>
public sealed record KundaliAvakhadaTableResponse(
    string Varna,
    string Vashya,
    string Yoni,
    string Gana,
    string Nadi,
    string Tatva,
    string MoonSign,
    string MoonSignLord,
    string Nakshatra,
    int NakshatraPada,
    string NakshatraLord,
    string? Lagna,
    string? LagnaLord,
    string SunSignSidereal,
    string SunSignTropical,
    KundaliAvakhadaClassResponse? Paya,
    KundaliAvakhadaClassResponse PayaByNakshatra,
    KundaliAvakhadaClassResponse Yunja,
    KundaliNamaksharResponse Namakshar,
    KundaliFavourablePointsResponse FavourablePoints,
    KundaliGhatakResponse Ghatak)
{
    public static KundaliAvakhadaTableResponse From(KShared.KundaliAvakhada value) => new(value.Varna, value.Vashya,
        value.Yoni, value.Gana, value.Nadi, value.Tatva, value.MoonSign, value.MoonSignLord, value.Nakshatra,
        value.NakshatraPada, value.NakshatraLord, value.Lagna, value.LagnaLord, value.SunSignSidereal,
        value.SunSignTropical,
        value.Paya is null ? null : KundaliAvakhadaClassResponse.From(value.Paya),
        KundaliAvakhadaClassResponse.From(value.PayaByNakshatra), KundaliAvakhadaClassResponse.From(value.Yunja),
        KundaliNamaksharResponse.From(value.Namakshar), KundaliFavourablePointsResponse.From(value.FavourablePoints),
        KundaliGhatakResponse.From(value.Ghatak));
}

/// <summary>A classified value and the convention code of the table it was read by.</summary>
public sealed record KundaliAvakhadaClassResponse(string Value, string Convention)
{
    public static KundaliAvakhadaClassResponse From(KShared.KundaliAvakhadaClass value) =>
        new(value.Value, value.Convention);
}

/// <summary>The name syllable of the Moon's nakshatra pada, transliterated and in Devanagari.</summary>
public sealed record KundaliNamaksharResponse(string Syllable, string Devanagari, string Convention)
{
    public static KundaliNamaksharResponse From(KShared.KundaliNamakshar value) =>
        new(value.Syllable, value.Devanagari, value.Convention);
}

/// <summary>Favourable points read from <c>lord</c> (the Moon-sign lord).</summary>
public sealed record KundaliFavourablePointsResponse(string Lord, string Weekday, int Number, string Colour,
    string Gem, string Direction, string Deity, string Convention)
{
    public static KundaliFavourablePointsResponse From(KShared.KundaliFavourablePoints value) => new(value.Lord,
        value.Weekday, value.Number, value.Colour, value.Gem, value.Direction, value.Deity, value.Convention);
}

/// <summary>The Ghatak chakra row of the Moon sign; <c>tithis</c> are the group's tithi numbers within a paksha.</summary>
public sealed record KundaliGhatakResponse(string Month, string TithiGroup, IReadOnlyList<int> Tithis, string Weekday,
    string Nakshatra, string Yoga, string Karana, int Prahar, string MoonSignMale, string MoonSignFemale,
    string LagnaSameSex, string LagnaOppositeSex, string Convention)
{
    public static KundaliGhatakResponse From(KShared.KundaliGhatak value) => new(value.Month, value.TithiGroup,
        value.Tithis, value.Weekday, value.Nakshatra, value.Yoga, value.Karana, value.Prahar, value.MoonSignMale,
        value.MoonSignFemale, value.LagnaSameSex, value.LagnaOppositeSex, value.Convention);
}

/// <summary>Natural, temporal and compound relationships (BPHS 3.55-58) as 42 directed pairs over <c>grahas</c>.</summary>
public sealed record KundaliFriendshipResponse(
    string RulesVersion,
    IReadOnlyList<string> Grahas,
    IReadOnlyList<KundaliGrahaRelationResponse> Relations,
    IReadOnlyList<KundaliUnsupportedResponse> Unsupported)
{
    public static KundaliFriendshipResponse From(KShared.KundaliFriendshipSection value) => new(value.RulesVersion,
        value.Grahas, value.Relations.Select(KundaliGrahaRelationResponse.From).ToArray(),
        value.Unsupported.Select(KundaliUnsupportedResponse.From).ToArray());
}

/// <summary>How <c>graha</c> regards <c>towards</c>. <c>temporal</c>/<c>compound</c> are null without both positions.</summary>
public sealed record KundaliGrahaRelationResponse(string Graha, string Towards, string Natural, string? Temporal,
    string? Compound)
{
    public static KundaliGrahaRelationResponse From(KShared.KundaliGrahaRelation value) =>
        new(value.From, value.To, value.Natural, value.Temporal, value.Compound);
}

/// <summary>Jaimini Chara karakas under <c>scheme</c> (BPHS 32.3-17) and the Sthira karakas (BPHS 32.18-24).</summary>
public sealed record KundaliKarakasResponse(
    string RulesVersion,
    string Scheme,
    IReadOnlyList<string> Schemes,
    IReadOnlyList<KundaliCharaKarakaResponse> Chara,
    IReadOnlyList<KundaliSthiraKarakaResponse> Sthira,
    IReadOnlyList<KundaliUnsupportedResponse> Unsupported)
{
    public static KundaliKarakasResponse From(KShared.KundaliKarakasSection value) => new(value.RulesVersion,
        value.Scheme, value.Schemes, value.Chara.Select(KundaliCharaKarakaResponse.From).ToArray(),
        value.Sthira.Select(KundaliSthiraKarakaResponse.From).ToArray(),
        value.Unsupported.Select(KundaliUnsupportedResponse.From).ToArray());
}

/// <summary>One chara karaka; <c>degreesInSign</c> is the ranked quantity (Rahu: 30 minus his degrees).</summary>
public sealed record KundaliCharaKarakaResponse(string Role, string Graha, double DegreesInSign, bool TiedWithPrevious)
{
    public static KundaliCharaKarakaResponse From(KShared.KundaliCharaKaraka value) =>
        new(value.Role, value.Graha, value.DegreesInSign, value.TiedWithPrevious);
}

/// <summary>One fixed karaka.</summary>
public sealed record KundaliSthiraKarakaResponse(string Graha, string Signifies, string? Note)
{
    public static KundaliSthiraKarakaResponse From(KShared.KundaliSthiraKaraka value) =>
        new(value.Graha, value.Signifies, value.Note);
}

/// <summary>Baladi, Jagradadi and Deeptadi avasthas (BPHS 45.3-10) of the seven grahas.</summary>
public sealed record KundaliAvasthasResponse(
    string RulesVersion,
    IReadOnlyList<KundaliGrahaAvasthaResponse> Grahas,
    IReadOnlyList<KundaliUnsupportedResponse> Unsupported)
{
    public static KundaliAvasthasResponse From(KShared.KundaliAvasthasSection value) => new(value.RulesVersion,
        value.Grahas.Select(KundaliGrahaAvasthaResponse.From).ToArray(),
        value.Unsupported.Select(KundaliUnsupportedResponse.From).ToArray());
}

/// <summary>One graha's states; <c>deeptadiOverlays</c> carries <c>vikala</c> and/or <c>kopa</c>.</summary>
public sealed record KundaliGrahaAvasthaResponse(string Graha, string Baladi, string Jagradadi, string Deeptadi,
    IReadOnlyList<string> DeeptadiOverlays)
{
    public static KundaliGrahaAvasthaResponse From(KShared.KundaliGrahaAvastha value) =>
        new(value.Graha, value.Baladi, value.Jagradadi, value.Deeptadi, value.DeeptadiOverlays);
}
