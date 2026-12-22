namespace MyVedicStar.Kundali.Shared;

/// <summary>Reason codes specific to the chart-details sections.</summary>
public static class KundaliDetailsReasons
{
    /// <summary>The attribute has competing tables in the literature and no cited source is checked in, so it is not
    /// published rather than filled from one of them.</summary>
    public const string NoCitedSource = "no-cited-source";

    /// <summary>The Sun does not rise or set at the birth place on the birth day, so sunrise-based values do not exist.</summary>
    public const string NoSunrise = "no-sunrise";
}

/// <summary>Basic details: the birth data, the Panchang in force at birth and the astronomical constants.</summary>
/// <param name="Panchang">Null when the birth time is not exact; named in <paramref name="Unsupported"/>.</param>
/// <param name="Astronomy">Null when the birth time is not exact; named in <paramref name="Unsupported"/>.</param>
public sealed record KundaliBasicDetailsSection(
    string RulesVersion,
    KundaliBirthData Birth,
    KundaliBirthPanchang? Panchang,
    KundaliAstronomicalData? Astronomy,
    IReadOnlyList<KundaliUnsupportedField> Unsupported);

/// <summary>The birth inputs and the times derived from them.</summary>
/// <param name="BirthTimeMode">The profile's birth-time mode (Known, Approximate, Unknown).</param>
/// <param name="CivilWeekday">Weekday of the local birth date (midnight to midnight), English name.</param>
/// <param name="Utc">The birth instant in UTC; null without an exact time.</param>
/// <param name="ZoneOffsetMinutes">The civil zone's UTC offset at birth (DST included); null without an exact time.</param>
/// <param name="LocalMeanTimeCorrectionMinutes">Local mean time minus civil time, signed minutes.</param>
/// <param name="LocalMeanTime">Local mean time at the birth longitude, as a wall clock.</param>
public sealed record KundaliBirthData(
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
    DateTime? LocalMeanTime);

/// <summary>The Panchang at the birth moment.</summary>
/// <param name="TithiElapsed">Fraction of the tithi elapsed at birth, 0..1.</param>
/// <param name="Vara">The Hindu weekday (sunrise to sunrise); null where the Sun does not rise.</param>
/// <param name="IshtkaalGhati">Ghatis from sunrise to birth (1 ghati = 24 minutes).</param>
/// <param name="IshtkaalPala">Remaining palas (1 pala = 24 seconds).</param>
/// <param name="SunriseConvention">How sunrise is defined, e.g. <c>upper-limb-with-refraction</c>.</param>
public sealed record KundaliBirthPanchang(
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
    string SunriseConvention);

/// <summary>The astronomical constants the chart is cast with.</summary>
/// <param name="LocalSiderealTimeDegrees">Apparent local sidereal time in degrees (divide by 15 for hours).</param>
public sealed record KundaliAstronomicalData(
    string Ayanamsa,
    double AyanamsaDegrees,
    double JulianDayUt,
    double TrueObliquityDegrees,
    double LocalSiderealTimeDegrees);

/// <summary>The Avakhada chakra section, with Paya, Yunja, name syllable, favourable points and the Ghatak table.</summary>
public sealed record KundaliAvakhadaSection(
    string RulesVersion,
    KundaliAvakhada? Avakhada,
    IReadOnlyList<KundaliUnsupportedField> Unsupported);

/// <summary>The Avakhada attributes. Sign values are names from <see cref="KundaliSigns"/>.</summary>
/// <param name="Lagna">Null when the ascendant is withheld.</param>
/// <param name="Paya">Paya by the Moon's house from the Lagna; null (and named <c>Paya</c> in unsupported) when the
/// ascendant is withheld.</param>
public sealed record KundaliAvakhada(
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
    KundaliAvakhadaClass? Paya,
    KundaliAvakhadaClass PayaByNakshatra,
    KundaliAvakhadaClass Yunja,
    KundaliNamakshar Namakshar,
    KundaliFavourablePoints FavourablePoints,
    KundaliGhatak Ghatak);

/// <summary>A classified value and the code of the convention (table) it was read by.</summary>
public sealed record KundaliAvakhadaClass(string Value, string Convention);

/// <summary>The name syllable of the Moon's nakshatra pada.</summary>
public sealed record KundaliNamakshar(string Syllable, string Devanagari, string Convention);

/// <summary>Favourable points read from <paramref name="Lord"/> (the Moon-sign lord).</summary>
public sealed record KundaliFavourablePoints(string Lord, string Weekday, int Number, string Colour, string Gem,
    string Direction, string Deity, string Convention);

/// <summary>The Ghatak chakra row of the Moon sign. Signs are names from <see cref="KundaliSigns"/>.</summary>
/// <param name="Tithis">The tithi numbers of <paramref name="TithiGroup"/> within a paksha.</param>
public sealed record KundaliGhatak(string Month, string TithiGroup, IReadOnlyList<int> Tithis, string Weekday,
    string Nakshatra, string Yoga, string Karana, int Prahar, string MoonSignMale, string MoonSignFemale,
    string LagnaSameSex, string LagnaOppositeSex, string Convention);

/// <summary>Natural, temporal and five-fold relationships among the seven grahas.</summary>
public sealed record KundaliFriendshipSection(
    string RulesVersion,
    IReadOnlyList<string> Grahas,
    IReadOnlyList<KundaliGrahaRelation> Relations,
    IReadOnlyList<KundaliUnsupportedField> Unsupported);

/// <summary>How <paramref name="From"/> regards <paramref name="To"/>. Labels: friend/neutral/enemy (natural),
/// friend/enemy (temporal), great-friend..great-enemy (compound). Temporal and compound are null without positions.</summary>
public sealed record KundaliGrahaRelation(string From, string To, string Natural, string? Temporal, string? Compound);

/// <summary>Jaimini Chara karakas under one scheme, and the fixed (Sthira) karakas.</summary>
/// <param name="Chara">Empty when the positions it needs are withheld; named in <paramref name="Unsupported"/>.</param>
public sealed record KundaliKarakasSection(
    string RulesVersion,
    string Scheme,
    IReadOnlyList<string> Schemes,
    IReadOnlyList<KundaliCharaKaraka> Chara,
    IReadOnlyList<KundaliSthiraKaraka> Sthira,
    IReadOnlyList<KundaliUnsupportedField> Unsupported);

/// <summary>One chara karaka. <paramref name="DegreesInSign"/> is what the ranking used (for Rahu, 30 minus his degrees).</summary>
public sealed record KundaliCharaKaraka(string Role, string Graha, double DegreesInSign, bool TiedWithPrevious);

/// <summary>One fixed karaka.</summary>
public sealed record KundaliSthiraKaraka(string Graha, string Signifies, string? Note);

/// <summary>Baladi, Jagradadi and Deeptadi avasthas per graha.</summary>
public sealed record KundaliAvasthasSection(
    string RulesVersion,
    IReadOnlyList<KundaliGrahaAvastha> Grahas,
    IReadOnlyList<KundaliUnsupportedField> Unsupported);

/// <summary>One graha's states. <paramref name="DeeptadiOverlays"/> carries vikala and/or kopa when they apply.</summary>
public sealed record KundaliGrahaAvastha(string Graha, string Baladi, string Jagradadi, string Deeptadi,
    IReadOnlyList<string> DeeptadiOverlays);
