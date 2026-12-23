using MyVedicStar.Kundali.Business;
using MyVedicStar.Kundali.Calculation;

namespace MyVedicStar.Kundali.Integration;

/// <summary>
/// Adapts <see cref="TransitCalculator"/> to the business transit port. Mapping and delegation only: no astronomy and no
/// policy, so a change in the engine cannot be absorbed here.
/// </summary>
/// <remarks>
/// The calculator is constructed from the host's graha port and ayanamsa, which means this adapter inherits the same
/// publication gate: a graha whose longitude is withheld cannot produce a transit date. That is the intended
/// consequence - the engine can compute, seven bodies cannot yet be claimed, so Saturn and Jupiter transit dates are
/// reported as unsupported until their references land, rather than derived from an unproven position.
/// </remarks>
internal sealed class KundaliTransitAdapter(TransitCalculator calculator, IKundaliCalculationEngine natalEngine)
    : IKundaliCalculationEngine
{
    /// <summary>Days either side of the reference instant for ingress windows. Saturn stays in a sign for roughly two
    /// and a half years and Jupiter for about one, so two years each way always contains the surrounding ingress.</summary>
    private const int WindowDays = 730;

    public KundaliEngineResult Calculate(KundaliEngineInput input) => natalEngine.Calculate(input);

    public KundaliEngineDashaTimeline CalculateDashaTimeline(KundaliDashaQuery query) =>
        natalEngine.CalculateDashaTimeline(query);

    public KundaliEngineAnnualChart CalculateAnnualChart(KundaliAnnualChartQuery query) =>
        natalEngine.CalculateAnnualChart(query);

    public KundaliEngineGochar CalculateGochar(KundaliGocharQuery query)
    {
        ArgumentNullException.ThrowIfNull(query);

        var gaps = new List<KundaliEngineGap>();
        var placements = new List<KundaliEngineGocharGraha>(9);
        double? transitMoon = null;
        foreach (var (graha, longitude, retrograde, reason) in
                 calculator.For(query.Ayanamsa).AllPositions(NodaTime.Instant.FromDateTimeOffset(query.At.ToUniversalTime())))
        {
            if (longitude is not { } value || retrograde is not { } isRetrograde)
            {
                gaps.Add(new KundaliEngineGap($"Gochar/{graha}", reason ?? KundaliEngineReasons.NotImplemented));
                continue;
            }

            var placed = Gochar.Place(graha, value, isRetrograde, query.NatalAscendantLongitude,
                query.NatalMoonLongitude);
            placements.Add(new KundaliEngineGocharGraha(placed.Graha, placed.Longitude, placed.Sign,
                placed.Nakshatra, placed.Pada, placed.IsRetrograde, placed.HouseFromLagna, placed.HouseFromMoon));
            if (graha == "Moon")
                transitMoon = value;
        }

        if (transitMoon is not { } moon)
            return new KundaliEngineGochar(placements, null, null, Gochar.RulesVersion, gaps);

        var tara = Gochar.Tara(query.NatalMoonLongitude, moon);
        var chandra = Gochar.ChandraBala(query.NatalMoonLongitude, moon);
        return new KundaliEngineGochar(placements,
            new KundaliEngineTara(tara.JanmaNakshatra, tara.TransitNakshatra, tara.Position, tara.Name, tara.Quality),
            new KundaliEngineChandraBala(chandra.HouseFromMoon, chandra.Favourable), Gochar.RulesVersion, gaps);
    }

    public KundaliEngineTransits CalculateTransits(KundaliTransitQuery query)
    {
        ArgumentNullException.ThrowIfNull(query);

        var instant = NodaTime.Instant.FromDateTimeOffset(query.At.ToUniversalTime());
        var gaps = new List<KundaliEngineGap>();

        // Saturn drives both the ingress list and Sade Sati; Jupiter is independent. Separate blocks so a withheld
        // Jupiter position does not discard a valid Saturn answer - each gap is reported on its own.
        var transits = calculator.For(query.Input.Ayanamsa);
        var saturn = GrahaTransits(transits, "Saturn", instant, gaps);
        var jupiter = GrahaTransits(transits, "Jupiter", instant, gaps);

        var sadeSati = BuildSadeSati(transits, query, instant, gaps);

        return new KundaliEngineTransits(saturn.Sign, saturn.Windows, jupiter.Sign, jupiter.Windows, sadeSati, gaps,
            saturn.Longitude, saturn.IsRetrograde, jupiter.Longitude, jupiter.IsRetrograde);
    }

    private (string Sign, IReadOnlyList<KundaliSignWindow> Windows, double? Longitude, bool? IsRetrograde)
        GrahaTransits(TransitCalculator transits, string graha, NodaTime.Instant instant, List<KundaliEngineGap> gaps)
    {
        try
        {
            // Position first: the sign is derived from the same longitude here rather than looked up separately, so a
            // reader cannot see a sign from one instant and a longitude from another.
            var (longitude, isRetrograde) = transits.TransitPosition(graha, instant);
            var sign = MyVedicStar.Kundali.Shared.KundaliSigns.NameOf(transits.TransitSign(graha, instant));
            var windows = transits.WindowsAround(graha, instant, WindowDays)
                .Select(window => new KundaliSignWindow(window.Sign, window.StartUtc, window.EndUtc)).ToArray();
            return (sign, windows, longitude, isRetrograde);
        }
        catch (InvalidOperationException)
        {
            // The engine withholds a longitude whose accuracy is not yet claimed. A transit date derived from it would
            // be an unproven number presented as a dated event. The gap names the reason and the caller turns it into
            // an unsupported entry - the values stay null HERE because the engine, not the facade, withheld them.
            gaps.Add(new KundaliEngineGap(graha, KundaliEngineReasons.UnvalidatedReference));
            return (string.Empty, [], null, null);
        }
    }

    /// <summary>
    /// Sade Sati measured from the natal Moon. The natal result comes from the natal engine, not from a second
    /// calculation: reading the Moon at the reference instant would answer a different and meaningless question.
    /// </summary>
    private KundaliEngineSadeSati? BuildSadeSati(TransitCalculator transits, KundaliTransitQuery query, NodaTime.Instant instant,
        List<KundaliEngineGap> gaps)
    {
        var natal = natalEngine.Calculate(query.Input);
        if (natal.SiderealMoonLongitude is not { } moonLongitude)
        {
            // The natal Moon is itself withheld; its reason already names the cause (normally an inexact birth time).
            gaps.Add(new KundaliEngineGap("SadeSati", KundaliEngineReasons.RequiresExactBirthTime));
            return null;
        }

        try
        {
            return transits.SadeSati(moonLongitude, instant) is { } interval
                ? new KundaliEngineSadeSati(interval.MoonSign, interval.StartUtc, interval.EndUtc, interval.IsPartial,
                    interval.Phases.Select(phase => new KundaliEngineSadeSatiPhase(phase.Phase, phase.Sign,
                        phase.StartUtc, phase.EndUtc)).ToArray())
                : null;
        }
        catch (InvalidOperationException)
        {
            gaps.Add(new KundaliEngineGap("SadeSati", KundaliEngineReasons.UnvalidatedReference));
            return null;
        }
    }
}
