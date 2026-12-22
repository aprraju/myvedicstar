using MyVedicStar.Kundali.Shared;

namespace MyVedicStar.Kundali.Business;

/// <summary>
/// The chart-details rules as the business layer sees them: birth moment (time, Panchang, astronomy), Avakhada,
/// planetary friendship, Jaimini karakas and avasthas. Implemented over the pure calculation project by composition,
/// so Business takes no dependency on it.
/// </summary>
public interface IKundaliDetailsRules
{
    /// <summary>Rule-set versions, one per section, echoed in each response.</summary>
    string BasicDetailsVersion { get; }

    string AvakhadaVersion { get; }

    string FriendshipVersion { get; }

    string KarakasVersion { get; }

    string AvasthasVersion { get; }

    /// <summary>The supported chara karaka schemes; the first is the default.</summary>
    IReadOnlyList<string> KarakaSchemes { get; }

    /// <summary>Attribute names of the Avakhada table that have no cited source and are withheld.</summary>
    IReadOnlyList<string> WithheldAvakhadaAttributes { get; }

    /// <summary>The civil weekday of a local date, English name.</summary>
    string CivilWeekday(DateOnly date);

    /// <summary>Time, Panchang and astronomy of the birth moment; null when the birth time is not exact.</summary>
    KundaliBirthMoment? BirthMoment(KundaliEngineInput input);

    /// <summary>The Avakhada table from the sidereal Moon and Sun, the tropical Sun and the ascendant when published.</summary>
    KundaliAvakhada Avakhada(double moonSidereal, double sunSidereal, double sunTropical, double? ascendantSidereal);

    /// <summary>All 42 directed relationships; temporal/compound only for grahas present in <paramref name="signByGraha"/>.</summary>
    IReadOnlyList<KundaliGrahaRelation> Friendship(IReadOnlyDictionary<string, int>? signByGraha);

    /// <summary>The grahas the friendship matrices are defined for, in row order.</summary>
    IReadOnlyList<string> FriendshipGrahas { get; }

    /// <summary>Chara karakas under a scheme, or null when a required graha is missing.</summary>
    IReadOnlyList<KundaliCharaKaraka>? CharaKarakas(IReadOnlyDictionary<string, double> longitudes, string scheme);

    /// <summary>The fixed karakas.</summary>
    IReadOnlyList<KundaliSthiraKaraka> SthiraKarakas { get; }

    /// <summary>Avasthas for the seven grahas present in <paramref name="longitudes"/>.</summary>
    IReadOnlyList<KundaliGrahaAvastha> Avasthas(IReadOnlyDictionary<string, double> longitudes,
        IReadOnlyDictionary<string, bool> retrograde);
}

/// <summary>What the rules produce for an exact birth moment.</summary>
/// <param name="Panchang">The Panchang; its sunrise-based fields are null where the Sun does not rise.</param>
public sealed record KundaliBirthMoment(
    DateTimeOffset Utc,
    int ZoneOffsetMinutes,
    double LocalMeanTimeCorrectionMinutes,
    DateTime LocalMeanTime,
    KundaliBirthPanchang Panchang,
    double AyanamsaDegrees,
    double JulianDayUt,
    double TrueObliquityDegrees,
    double LocalSiderealTimeDegrees,
    double SunTropicalLongitude);

/// <summary>Default when composition supplies no rules: every member refuses, so a host without the calculation project
/// fails loudly instead of serving an empty table that looks like a computed one.</summary>
internal sealed class UnconfiguredDetailsRules : IKundaliDetailsRules
{
    private static InvalidOperationException Missing() => new("No Kundali details rules are registered.");

    public string BasicDetailsVersion => throw Missing();
    public string AvakhadaVersion => throw Missing();
    public string FriendshipVersion => throw Missing();
    public string KarakasVersion => throw Missing();
    public string AvasthasVersion => throw Missing();
    public IReadOnlyList<string> KarakaSchemes => throw Missing();
    public IReadOnlyList<string> WithheldAvakhadaAttributes => throw Missing();
    public IReadOnlyList<string> FriendshipGrahas => throw Missing();
    public IReadOnlyList<KundaliSthiraKaraka> SthiraKarakas => throw Missing();
    public string CivilWeekday(DateOnly date) => throw Missing();
    public KundaliBirthMoment? BirthMoment(KundaliEngineInput input) => throw Missing();

    public KundaliAvakhada Avakhada(double moonSidereal, double sunSidereal, double sunTropical,
        double? ascendantSidereal) => throw Missing();

    public IReadOnlyList<KundaliGrahaRelation> Friendship(IReadOnlyDictionary<string, int>? signByGraha) =>
        throw Missing();

    public IReadOnlyList<KundaliCharaKaraka>? CharaKarakas(IReadOnlyDictionary<string, double> longitudes,
        string scheme) => throw Missing();

    public IReadOnlyList<KundaliGrahaAvastha> Avasthas(IReadOnlyDictionary<string, double> longitudes,
        IReadOnlyDictionary<string, bool> retrograde) => throw Missing();
}
