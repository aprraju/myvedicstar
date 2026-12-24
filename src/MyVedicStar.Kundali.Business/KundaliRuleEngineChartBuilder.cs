using MyVedicStar.VedicProfiles.Shared;

namespace MyVedicStar.Kundali.Business;

/// <summary>
/// Builds the facts Star sends to the Rule Engine from the chart Star already calculated. It publishes exactly what the
/// yogas section itself trusts: a graha without a published longitude and sign is sent as withheld, and houses exist
/// only when the ascendant is published. Nothing personal is included.
/// </summary>
internal static class KundaliRuleEngineChartBuilder
{
    /// <summary>Withheld because the value has not passed its accuracy reference (Star <c>unvalidated-reference</c>).</summary>
    internal const string UnvalidatedReference = "unvalidated-reference";

    /// <summary>Withheld because the birth time is not known exactly.</summary>
    internal const string BirthTimeUnknown = "birth-time-unknown";

    private const double NakshatraSpan = 360.0 / 27;

    public static KundaliRuleEngineChart Build(KundaliEngineResult engine, KundaliAstronomyMetadata metadata,
        BirthTimeMode birthTimeMode, string calculationEngineVersion, IKundaliDignityRules dignity)
    {
        var ascendantSign = engine.SiderealAscendantLongitude is { } ascendant ? SignOf(ascendant) : (int?)null;
        var houseReason = ascendantSign is null
            ? birthTimeMode == BirthTimeMode.Known ? UnvalidatedReference : BirthTimeUnknown
            : null;
        var sun = Published(engine, "Sun");

        var planets = (engine.GrahaPositions ?? [])
            .Select(position => Planet(position, ascendantSign, houseReason, sun, dignity))
            .ToArray();

        return new KundaliRuleEngineChart(
            calculationEngineVersion,
            birthTimeMode switch
            {
                BirthTimeMode.Known => "Exact",
                BirthTimeMode.Approximate => "Approximate",
                _ => "Unknown",
            },
            metadata.Ayanamsa,
            metadata.HouseSystem,
            metadata.NodeType.Equals("Mean", StringComparison.OrdinalIgnoreCase) ? "MeanNode" : metadata.NodeType,
            metadata.AspectMethod,
            engine.SiderealAscendantLongitude,
            houseReason,
            planets);
    }

    private static KundaliRuleEnginePlanet Planet(KundaliEngineGrahaPosition position, int? ascendantSign,
        string? houseReason, KundaliEngineGrahaPosition? sun, IKundaliDignityRules dignity)
    {
        if (position.SiderealLongitude is not { } longitude || position.Sign is null)
            return new KundaliRuleEnginePlanet(position.Graha, null, null, null, position.Retrograde, null, null, null,
                UnvalidatedReference, houseReason ?? UnvalidatedReference);

        var sign = SignOf(longitude);
        return new KundaliRuleEnginePlanet(
            position.Graha,
            sign,
            longitude,
            ascendantSign is { } lagna ? ((sign - lagna + 12) % 12) + 1 : null,
            position.Retrograde,
            Combust(position, longitude, sun, dignity),
            (int)Math.Floor(longitude / NakshatraSpan) % 27,
            (int)Math.Floor(longitude % NakshatraSpan / (NakshatraSpan / 4)) + 1,
            null,
            houseReason);
    }

    /// <summary>Combustion needs the Sun's published longitude, and for Mercury and Venus the motion, since their orb
    /// depends on it. Without either the fact is left unknown rather than guessed.</summary>
    private static bool? Combust(KundaliEngineGrahaPosition position, double longitude,
        KundaliEngineGrahaPosition? sun, IKundaliDignityRules dignity)
    {
        if (sun?.SiderealLongitude is not { } sunLongitude)
            return null;
        if (position.Retrograde is null && position.Graha is "Mercury" or "Venus")
            return null;
        return dignity.IsCombust(position.Graha, longitude, sunLongitude, position.Retrograde ?? false);
    }

    private static KundaliEngineGrahaPosition? Published(KundaliEngineResult engine, string graha) =>
        (engine.GrahaPositions ?? []).FirstOrDefault(position =>
            position.Graha == graha && position.SiderealLongitude is not null && position.Sign is not null);

    private static int SignOf(double longitude) => ((int)Math.Floor(longitude / 30.0) % 12 + 12) % 12;
}
