using System.Security.Claims;
using MyVedicStar.Kundali.Shared;

namespace MyVedicStar.Kundali.Business;

/// <summary>Gochar (transits of all nine grahas) read against the natal chart.</summary>
internal sealed partial class KundaliFacade
{
    public async Task<KundaliGocharSection> GetGocharAsync(ClaimsPrincipal user, Guid profileId, DateTimeOffset? at,
        CancellationToken token)
    {
        var display = await ReadOwnedDisplayAsync(user, profileId, token);
        var metadata = await metadataReader.GetAsync(user, token);
        var instant = at ?? clock.GetUtcNow();

        var natal = calculationEngine.Calculate(new KundaliEngineInput(
            display.BirthDate, display.BirthTimeMode, display.BirthTime, display.Latitude, display.Longitude,
            display.TimezoneId, metadata.Ayanamsa));

        var unsupported = new List<KundaliUnsupportedField>();
        if (natal.SiderealMoonLongitude is not { } natalMoon)
        {
            // Every gochar reading is counted from the natal Moon; without it there is nothing honest to show.
            unsupported.Add(new KundaliUnsupportedField(nameof(KundaliGocharSection.Grahas),
                natal.Gaps.FirstOrDefault(gap => gap.Path.Contains("Moon", StringComparison.Ordinal))?.Reason
                ?? KundaliUnsupportedReasons.EngineUnavailable));
            return new KundaliGocharSection(instant, display.TimezoneId, string.Empty, null, null, [], null, null,
                unsupported);
        }

        var natalAscendant = natal.SiderealAscendantLongitude;
        if (natalAscendant is null)
        {
            unsupported.Add(new KundaliUnsupportedField(nameof(KundaliGocharGraha.HouseFromLagna),
                KundaliUnsupportedReasons.UnvalidatedReference));
        }

        var gochar = calculationEngine.CalculateGochar(new KundaliGocharQuery(instant, natalMoon, natalAscendant,
            metadata.Ayanamsa));
        unsupported.AddRange(gochar.Gaps.Select(gap => new KundaliUnsupportedField(gap.Path, gap.Reason)));

        var (sarva, bhinna) = NatalAshtakavarga(natal, unsupported);
        var grahas = gochar.Gochar
            .Select(graha => new KundaliGocharGraha(
                graha.Graha,
                KundaliSigns.NameOf(graha.Sign),
                graha.Longitude,
                NakshatraNames[graha.Nakshatra],
                graha.Pada,
                graha.IsRetrograde,
                graha.HouseFromLagna,
                graha.HouseFromMoon,
                sarva?[graha.Sign],
                bhinna is not null && bhinna.TryGetValue(graha.Graha, out var own) ? own[graha.Sign] : null))
            .ToArray();

        return new KundaliGocharSection(
            instant,
            display.TimezoneId,
            gochar.RulesVersion,
            natalAscendant is { } lagna ? KundaliSigns.NameOf((int)Math.Floor(lagna / 30.0) % 12) : null,
            KundaliSigns.NameOf((int)Math.Floor(natalMoon / 30.0) % 12),
            grahas,
            gochar.Tara is { } tara
                ? new KundaliTaraBala(NakshatraNames[tara.JanmaNakshatra], NakshatraNames[tara.TransitNakshatra],
                    tara.Position, tara.Name, tara.Quality)
                : null,
            gochar.ChandraBala is { } chandra ? new KundaliChandraBala(chandra.HouseFromMoon, chandra.Favourable) : null,
            unsupported);
    }

    /// <summary>The natal Sarvashtakavarga and each planet's Bhinnashtakavarga, by sign; both null when a reference
    /// point is withheld (a partial table would look complete and be wrong).</summary>
    private (IReadOnlyList<int>? Sarva, Dictionary<string, int[]>? Bhinna) NatalAshtakavarga(
        KundaliEngineResult natal, List<KundaliUnsupportedField> unsupported)
    {
        var scratch = new List<KundaliUnsupportedField>();
        var signByReference = SignByReference(natal, scratch);
        if (signByReference.Count < AshtakavargaScored().Count + 1)
        {
            unsupported.Add(new KundaliUnsupportedField(nameof(KundaliGocharGraha.SavBindus),
                KundaliUnsupportedReasons.UnvalidatedReference));
            return (null, null);
        }

        var bhinna = ashtakavargaRules.ScoredPlanets.ToDictionary(planet => planet,
            planet => ashtakavargaRules.Bhinna(planet, signByReference).ToArray(), StringComparer.Ordinal);
        return (ashtakavargaRules.Sarva(bhinna), bhinna);
    }
}
