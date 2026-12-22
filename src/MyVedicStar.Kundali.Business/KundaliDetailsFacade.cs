using System.Security.Claims;
using MyVedicStar.Kundali.Shared;
using MyVedicStar.Shared.Exceptions;
using MyVedicStar.VedicProfiles.Shared;

namespace MyVedicStar.Kundali.Business;

/// <summary>
/// The chart-details sections of a Kundali: basic details, Avakhada, planetary friendship, Jaimini karakas and
/// avasthas. A separate facade from <see cref="IKundaliFacade"/> because these are read-only projections of one birth
/// chart with no aggregate, revision or persistence of their own. Same ownership rule: a foreign or unknown profile is
/// a 404.
/// </summary>
public interface IKundaliDetailsFacade
{
    /// <summary>Birth data, the Panchang at birth and the astronomical constants.</summary>
    Task<KundaliBasicDetailsSection> GetBasicDetailsAsync(ClaimsPrincipal user, Guid profileId, CancellationToken token);

    /// <summary>The Avakhada chakra; favourable points and Ghatak are reported as unavailable with a reason.</summary>
    Task<KundaliAvakhadaSection> GetAvakhadaAsync(ClaimsPrincipal user, Guid profileId, CancellationToken token);

    /// <summary>Natural, temporal and compound relationships among the seven grahas.</summary>
    Task<KundaliFriendshipSection> GetFriendshipAsync(ClaimsPrincipal user, Guid profileId, CancellationToken token);

    /// <summary>Chara karakas under <paramref name="scheme"/> (null = default) and the Sthira karakas. An unknown scheme
    /// is a validation error, never a silent fallback.</summary>
    Task<KundaliKarakasSection> GetKarakasAsync(ClaimsPrincipal user, Guid profileId, string? scheme,
        CancellationToken token);

    /// <summary>Baladi, Jagradadi and Deeptadi avasthas of the seven grahas.</summary>
    Task<KundaliAvasthasSection> GetAvasthasAsync(ClaimsPrincipal user, Guid profileId, CancellationToken token);
}

internal sealed class KundaliDetailsFacade(IKundaliProfileReader profiles,
    IKundaliAstronomyMetadataReader metadataReader, IKundaliCalculationEngine calculationEngine,
    IKundaliDetailsRules rules) : IKundaliDetailsFacade
{
    private const string AscendantPath = "Ascendant";

    public async Task<KundaliBasicDetailsSection> GetBasicDetailsAsync(ClaimsPrincipal user, Guid profileId,
        CancellationToken token)
    {
        var (display, input, _) = await ReadAsync(user, profileId, token, calculate: false);
        var unsupported = new List<KundaliUnsupportedField>();
        var moment = rules.BirthMoment(input);

        var birth = new KundaliBirthData(display.BirthDate, display.BirthTime, display.BirthTimeMode.ToString(),
            rules.CivilWeekday(display.BirthDate), display.PlaceName, display.Latitude, display.Longitude,
            display.TimezoneId, moment?.Utc, moment?.ZoneOffsetMinutes, moment?.LocalMeanTimeCorrectionMinutes,
            moment?.LocalMeanTime);

        if (moment is null)
        {
            var reason = TimeReason(display.BirthTimeMode);
            unsupported.Add(new KundaliUnsupportedField(nameof(KundaliBasicDetailsSection.Panchang), reason));
            unsupported.Add(new KundaliUnsupportedField(nameof(KundaliBasicDetailsSection.Astronomy), reason));
            return new KundaliBasicDetailsSection(rules.BasicDetailsVersion, birth, null, null, unsupported);
        }

        if (moment.Panchang.Sunrise is null)
            unsupported.Add(new KundaliUnsupportedField("Panchang.Sunrise", KundaliDetailsReasons.NoSunrise));

        var metadata = await metadataReader.GetAsync(user, token);
        var astronomy = new KundaliAstronomicalData(metadata.Ayanamsa, moment.AyanamsaDegrees, moment.JulianDayUt,
            moment.TrueObliquityDegrees, moment.LocalSiderealTimeDegrees);
        return new KundaliBasicDetailsSection(rules.BasicDetailsVersion, birth, moment.Panchang, astronomy, unsupported);
    }

    public async Task<KundaliAvakhadaSection> GetAvakhadaAsync(ClaimsPrincipal user, Guid profileId,
        CancellationToken token)
    {
        var (display, input, engine) = await ReadAsync(user, profileId, token, calculate: true);
        var unsupported = new List<KundaliUnsupportedField>();
        foreach (var attribute in rules.WithheldAvakhadaAttributes)
            unsupported.Add(new KundaliUnsupportedField(attribute, KundaliDetailsReasons.NoCitedSource));
        unsupported.Add(new KundaliUnsupportedField("favourablePoints", KundaliDetailsReasons.NoCitedSource));
        unsupported.Add(new KundaliUnsupportedField("ghatak", KundaliDetailsReasons.NoCitedSource));

        var moment = rules.BirthMoment(input);
        if (engine!.SiderealMoonLongitude is not { } moon || engine.SiderealSunLongitude is not { } sun
                                                          || moment is null)
        {
            unsupported.Insert(0, new KundaliUnsupportedField(nameof(KundaliAvakhadaSection.Avakhada),
                TimeReason(display.BirthTimeMode)));
            return new KundaliAvakhadaSection(rules.AvakhadaVersion, null, unsupported);
        }

        if (engine.SiderealAscendantLongitude is null)
            unsupported.Add(new KundaliUnsupportedField(nameof(KundaliAvakhada.Lagna), AscendantReason(engine)));

        return new KundaliAvakhadaSection(rules.AvakhadaVersion,
            rules.Avakhada(moon, sun, moment.SunTropicalLongitude, engine.SiderealAscendantLongitude), unsupported);
    }

    public async Task<KundaliFriendshipSection> GetFriendshipAsync(ClaimsPrincipal user, Guid profileId,
        CancellationToken token)
    {
        var (display, _, engine) = await ReadAsync(user, profileId, token, calculate: true);
        var unsupported = new List<KundaliUnsupportedField>();
        var longitudes = Longitudes(engine!);
        var signs = longitudes.ToDictionary(pair => pair.Key, pair => SignOf(pair.Value), StringComparer.Ordinal);

        foreach (var graha in rules.FriendshipGrahas.Where(graha => !signs.ContainsKey(graha)))
            unsupported.Add(new KundaliUnsupportedField($"temporal.{graha}", GrahaReason(display, engine!, graha)));

        return new KundaliFriendshipSection(rules.FriendshipVersion, rules.FriendshipGrahas, rules.Friendship(signs),
            unsupported);
    }

    public async Task<KundaliKarakasSection> GetKarakasAsync(ClaimsPrincipal user, Guid profileId, string? scheme,
        CancellationToken token)
    {
        var requested = string.IsNullOrWhiteSpace(scheme) ? rules.KarakaSchemes[0] : scheme.Trim().ToLowerInvariant();
        if (!rules.KarakaSchemes.Contains(requested, StringComparer.Ordinal))
            throw new ValidationException(
                $"Unknown karaka scheme. Supported values are {string.Join(", ", rules.KarakaSchemes)}.");

        var (display, _, engine) = await ReadAsync(user, profileId, token, calculate: true);
        var unsupported = new List<KundaliUnsupportedField>();
        var chara = rules.CharaKarakas(Longitudes(engine!), requested);
        if (chara is null)
            unsupported.Add(new KundaliUnsupportedField(nameof(KundaliKarakasSection.Chara),
                GrahaReason(display, engine!, null)));

        return new KundaliKarakasSection(rules.KarakasVersion, requested, rules.KarakaSchemes, chara ?? [],
            rules.SthiraKarakas, unsupported);
    }

    public async Task<KundaliAvasthasSection> GetAvasthasAsync(ClaimsPrincipal user, Guid profileId,
        CancellationToken token)
    {
        var (display, _, engine) = await ReadAsync(user, profileId, token, calculate: true);
        var longitudes = Longitudes(engine!);
        var retrograde = (engine!.GrahaPositions ?? [])
            .Where(position => position.Retrograde.HasValue)
            .ToDictionary(position => position.Graha, position => position.Retrograde!.Value, StringComparer.Ordinal);
        var grahas = rules.Avasthas(longitudes, retrograde);

        var unsupported = rules.FriendshipGrahas
            .Where(graha => !longitudes.ContainsKey(graha))
            .Select(graha => new KundaliUnsupportedField(graha, GrahaReason(display, engine, graha)))
            .ToList();
        return new KundaliAvasthasSection(rules.AvasthasVersion, grahas, unsupported);
    }

    private async Task<(KundaliProfileDisplay Display, KundaliEngineInput Input, KundaliEngineResult? Engine)> ReadAsync(
        ClaimsPrincipal user, Guid profileId, CancellationToken token, bool calculate)
    {
        if (profileId == Guid.Empty) throw new ResourceNotFoundException(KundaliErrors.ProfileNotFound);
        var display = await profiles.GetDisplayAsync(user, profileId, token)
                      ?? throw new ResourceNotFoundException(KundaliErrors.ProfileNotFound);
        var metadata = await metadataReader.GetAsync(user, token);
        var input = new KundaliEngineInput(display.BirthDate, display.BirthTimeMode, display.BirthTime,
            display.Latitude, display.Longitude, display.TimezoneId, metadata.Ayanamsa);
        return (display, input, calculate ? calculationEngine.Calculate(input) : null);
    }

    private static Dictionary<string, double> Longitudes(KundaliEngineResult engine) =>
        (engine.GrahaPositions ?? [])
        .Where(position => position.SiderealLongitude.HasValue)
        .ToDictionary(position => position.Graha, position => position.SiderealLongitude!.Value,
            StringComparer.Ordinal);

    private static string TimeReason(BirthTimeMode mode) => mode switch
    {
        BirthTimeMode.Approximate => KundaliUnsupportedReasons.BirthTimeApproximate,
        BirthTimeMode.Known => KundaliUnsupportedReasons.EngineUnavailable,
        _ => KundaliUnsupportedReasons.BirthTimeUnknown,
    };

    /// <summary>Why a graha (or, with null, any graha) has no position: the birth time when it is not exact, otherwise
    /// the engine's own reason.</summary>
    private static string GrahaReason(KundaliProfileDisplay display, KundaliEngineResult engine, string? graha)
    {
        if (display.BirthTimeMode != BirthTimeMode.Known)
            return TimeReason(display.BirthTimeMode);
        var position = (engine.GrahaPositions ?? []).FirstOrDefault(p =>
            !p.SiderealLongitude.HasValue && (graha is null || p.Graha == graha));
        return position is null
            ? KundaliUnsupportedReasons.EngineUnavailable
            : KundaliUnsupportedReasons.UnvalidatedReference;
    }

    private static string AscendantReason(KundaliEngineResult engine) =>
        engine.Gaps.FirstOrDefault(gap => gap.Path == AscendantPath)?.Reason
        ?? KundaliUnsupportedReasons.UnvalidatedReference;

    private static int SignOf(double longitude) => (int)Math.Floor((((longitude % 360.0) + 360.0) % 360.0) / 30.0) % 12;
}
