using System.Security.Claims;
using MyVedicStar.Kundali.Shared;

namespace MyVedicStar.Kundali.Business;

internal sealed partial class KundaliFacade
{
    /// <summary>The house frame the bhava rules use, as the wire names it.</summary>
    private const string EqualFromLagnaHouseSystem = "equal-from-lagna";

    /// <summary>
    /// Bhava Chalit for an owned profile: the twelve bhava arcs in the documented equal-from-Lagna frame (the frame Bhava
    /// Bala uses), the grahas each arc holds, and the BPHS 26 sphuta drishti of the seven grahas on each bhava madhya.
    /// </summary>
    /// <remarks>
    /// Everything here hangs on the Lagna degree, so a withheld ascendant withholds the section with the ascendant's own
    /// reason. Drishti needs all seven grahas (the Moon's and Mercury's nature depend on the others), so a withheld one
    /// withholds the aspect table rather than publishing a partial one.
    /// </remarks>
    public async Task<KundaliBhavasSection> GetBhavasAsync(ClaimsPrincipal user, Guid profileId,
        CancellationToken token)
    {
        var display = await ReadOwnedDisplayAsync(user, profileId, token);
        var metadata = await metadataReader.GetAsync(user, token);

        var engine = calculationEngine.Calculate(new KundaliEngineInput(
            display.BirthDate, display.BirthTimeMode, display.BirthTime, display.Latitude, display.Longitude,
            display.TimezoneId, metadata.Ayanamsa));

        if (engine.SiderealAscendantLongitude is not { } ascendant)
        {
            return new KundaliBhavasSection(EqualFromLagnaHouseSystem, bhavaRules.RulesVersion, [], null,
                [new KundaliUnsupportedField(nameof(KundaliBhavasSection.Bhavas), AscendantReasonOf(engine))]);
        }

        var (published, withheld) = NatalGrahaPlacements.From(engine);
        var longitudes = published.ToDictionary(graha => graha.Name, graha => graha.Longitude, StringComparer.Ordinal);
        var unsupported = withheld
            .Select(graha => new KundaliUnsupportedField(graha.Name, graha.Reason))
            .ToList();

        var bhavas = bhavaRules.Bhavas(ascendant, longitudes)
            .Select(arc => new KundaliBhava(arc.Number,
                arc.Start, KundaliSigns.NameOf(SignOfLongitude(arc.Start)),
                arc.Mid, KundaliSigns.NameOf(SignOfLongitude(arc.Mid)),
                arc.End, KundaliSigns.NameOf(SignOfLongitude(arc.End)),
                arc.Planets))
            .ToArray();

        return new KundaliBhavasSection(EqualFromLagnaHouseSystem, bhavaRules.RulesVersion, bhavas,
            BhavaAspects(ascendant, longitudes, withheld), unsupported);
    }

    /// <summary>Drishti on the madhyas, or null when a graha the rule needs is withheld.</summary>
    private KundaliBhavaAspects? BhavaAspects(double ascendant, IReadOnlyDictionary<string, double> longitudes,
        IReadOnlyList<WithheldNatalGraha> withheld)
    {
        if (bhavaRules.AspectingPlanets.Any(planet => !longitudes.ContainsKey(planet)))
            return null;

        var rows = bhavaRules.AspectsOnMadhyas(ascendant, longitudes)
            .Select(aspect => new KundaliBhavaAspectRow(aspect.Planet, aspect.IsBenefic ? "benefic" : "malefic",
                aspect.Virupas.Select(value => Math.Round(value, 2)).ToArray()))
            .ToArray();

        // A graha outside the rule (Rahu, Ketu) is named, never given a zero; a withheld one keeps its own reason.
        var outside = NatalGrahaPlacements.All
            .Where(graha => !bhavaRules.AspectingPlanets.Contains(graha))
            .Select(graha => new KundaliUnsupportedField(graha,
                withheld.FirstOrDefault(item => item.Name == graha)?.Reason
                ?? KundaliUnsupportedReasons.RuleNotImplemented))
            .ToArray();

        return new KundaliBhavaAspects(bhavaRules.DrishtiRulesVersion, rows, outside);
    }
}
