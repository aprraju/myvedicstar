using MyVedicStar.Astronomy.Calculation;
using MyVedicStar.Kundali.Shared;

namespace MyVedicStar.Kundali.Calculation;

/// <summary>Lays the Jaimini points and the upagrahas out as the published sections: tables plus sign charts (twelve
/// houses from Aries, each holding the points in it). No rule of its own - those are in <see cref="Jaimini"/> and
/// <see cref="UpagrahaCalculator"/>.</summary>
public sealed class SpecialPointsSectionBuilder(IAyanamsa ayanamsa, ISunEventCalculator sunEvents,
    AscendantValidation ascendantGate)
{
    /// <summary>The Chara karaka schemes the Atmakaraka can be taken under; the first is the default.</summary>
    public static IReadOnlyList<string> KarakaSchemes => JaiminiKarakas.Schemes;

    public KundaliJaiminiSection Jaimini(IReadOnlyDictionary<string, double> longitudes, double ascendant,
        string karakaScheme)
    {
        ArgumentNullException.ThrowIfNull(longitudes);
        var points = MyVedicStar.Kundali.Calculation.Jaimini.Compute(longitudes, ascendant, karakaScheme);
        var karakamsa = KundaliSigns.NameOf(points.KarakamsaSign);

        var rashi = longitudes.Select(pair => (pair.Key, pair.Value)).ToArray();
        var navamsa = longitudes
            .Select(pair => (pair.Key, DivisionalCharts.SignIn(9, pair.Value) * 30.0
                                       + (Wrap(pair.Value) * 9.0 % 30.0)))
            .ToArray();
        var padas = points.Padas.Select(pada => (Label(pada.House), pada.Sign * 30.0)).ToArray();

        return new KundaliJaiminiSection(karakaScheme,
            KundaliSpecialPointsConventions.PadaRules,
            new KundaliAtmakaraka(points.Atmakaraka.Graha, Math.Round(points.Atmakaraka.DegreesInSign, 6)),
            karakamsa,
            Chart(rashi, karakamsa),
            Chart(navamsa, karakamsa),
            points.Padas.Select(pada => new KundaliArudhaPada(Label(pada.House), pada.House,
                KundaliSigns.NameOf(pada.Sign), pada.Lord, pada.Exception)).ToArray(),
            Chart(padas, SignName(ascendant)),
            []);
    }

    public KundaliUpagrahasSection Upagrahas(KundaliCalculationRequest request,
        IReadOnlyDictionary<string, double> longitudes, double? ascendant)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(longitudes);
        var calculator = new UpagrahaCalculator(ayanamsa, sunEvents, ascendantGate);
        var set = calculator.Compute(request, longitudes["Sun"]);

        var upagrahas = set.SunBased.Select(point => ToPort(point, "sun"))
            .Concat(set.TimeBased.Select(point => ToPort(point, "time")))
            .ToArray();
        var placements = longitudes.Select(pair => (pair.Key, pair.Value))
            .Concat(upagrahas.Select(point => (point.Name, point.Longitude)))
            .ToArray();

        return new KundaliUpagrahasSection(KundaliSpecialPointsConventions.UpagrahaRules, upagrahas,
            set.TimeBasedWithheldReason,
            Chart(placements, ascendant is { } lagna ? SignName(lagna) : null), []);
    }

    private static KundaliUpagraha ToPort(Upagraha point, string basis)
    {
        var (nakshatra, pada) = KundaliNakshatras.Of(point.Longitude);
        return new KundaliUpagraha(point.Name, basis, Math.Round(point.Longitude, 6), SignName(point.Longitude),
            (decimal)Math.Round(point.Longitude % 30.0, 4), nakshatra, pada);
    }

    /// <summary>A sign chart: twelve houses from Aries, each holding the points that fall in it.</summary>
    private static KundaliSignChart Chart(IReadOnlyList<(string Name, double Longitude)> points, string? first) =>
        new(KundaliSigns.All.Select((sign, index) => new KundaliChartHouse(sign,
                points.Where(point => SignIndex(point.Longitude) == index)
                    .Select(point => new KundaliChartPlacement(point.Name, sign,
                        Math.Min((decimal)Math.Round(Wrap(point.Longitude) % 30.0, 4), 29.9999m)))
                    .ToArray()))
            .ToArray(), first);

    private static double Wrap(double degrees) => ((degrees % 360.0) + 360.0) % 360.0;

    private static string Label(int house) => $"A{house}";

    private static int SignIndex(double longitude) => (int)Math.Floor(Wrap(longitude) / 30.0) % 12;

    private static string SignName(double longitude) => KundaliSigns.NameOf(SignIndex(longitude));
}

