using System.Text.Json;
using MyVedicDay.Astronomy;
using MyVedicStar.Astronomy.Core;

namespace MyVedicDay.Astronomy.Tests.Calculation;

/// <summary>
/// api#282. Per-stage analytical validation of the planetary series against JPL Horizons across a 7-epoch grid.
/// </summary>
/// <remarks>
/// <para>
/// <b>The grid.</b> 1901, 1934, 1967, <b>J2000</b>, 2033, 2066, 2099 — ~33-year spacing across the supported range,
/// with J2000 held as the <b>zero-precession control</b> (precession is exactly 0″ there, so that column isolates the
/// series' own element error) and one epoch just inside each edge to catch element-fit drift.
/// </para>
/// <para>
/// <b>Planets only, and deliberately so.</b> Sun, Moon and Mean Node are mean-equinox-of-<i>date</i>; the planets are
/// J2000. Putting them in one table is the defect api#279 fixed, so they are not in this fixture at all and this harness
/// would not accept them if they were.
/// </para>
/// <para>
/// <b>What this does NOT do.</b> It derives no threshold. The owner target stays 1″ for planets; where a body misses it
/// the achieved envelope is recorded as a documented capability limit, never as a new budget. No tolerance is widened.
/// </para>
/// <para>
/// <b>Seven samples is not a distribution.</b> A 95th percentile over seven values is a <i>description</i>, not a
/// statistic. The report says so in those words rather than implying a distribution.
/// </para>
/// </remarks>
public sealed class PlanetaryValidationHarness
{
    public const string FileName = "planetary-validation-epochs.json";

    private static readonly JsonSerializerOptions Options = new() { PropertyNamingPolicy = JsonNamingPolicy.CamelCase };

    private static readonly Lazy<ValidationFixture> Fixture = new(() => Load(HorizonsCorpusTests.FindSolutionRoot()));

    public static ValidationFixture Data => Fixture.Value;

    public static ValidationFixture Load(string root)
    {
        var direct = Path.Combine(root, FileName);
        var nested = Path.Combine(root, "astronomy", FileName);
        var path = File.Exists(direct) ? direct : nested;
        if (!File.Exists(path))
            throw new FileNotFoundException($"api#282 validation fixture '{FileName}' is missing at '{direct}' or '{nested}'.", path);

        return JsonSerializer.Deserialize<ValidationFixture>(File.ReadAllText(path), Options)
               ?? throw new InvalidOperationException($"Validation fixture '{FileName}' is empty or invalid.");
    }

    /// <summary>
    /// Compares every fixture row against the engine, applying the frame rotation the planets require.
    /// </summary>
    /// <remarks>
    /// The planet series is J2000; the rows are ecliptic of date. The SAME function the reference generator uses
    /// (`EclipticOfDate.PrecessionArcseconds`) performs the rotation, so the two sides cannot be precessed by
    /// implementations that disagree — the follow-on bug api#281 closed.
    /// </remarks>
    public static IReadOnlyList<ValidationSample> Samples()
    {
        var planets = new MeeusGrahaPositionsProvider();
        var samples = new List<ValidationSample>();

        foreach (var row in Data.Rows)
        {
            var graha = row.Body switch
            {
                "Mercury" => Graha.Mercury,
                "Venus" => Graha.Venus,
                "Mars" => Graha.Mars,
                "Jupiter" => Graha.Jupiter,
                "Saturn" => Graha.Saturn,
                _ => throw new InvalidOperationException(
                    $"'{row.Body}' is not a planet and must not be in this fixture: Sun/Moon/Mean Node are " +
                    "mean-equinox-of-date and sharing a table with J2000 planets is the api#279 defect.")
            };

            var j2000 = planets.TropicalLongitude(graha, row.JulianDayUt);
            var ofDate = AngleMath.NormalizeDegrees(
                j2000 + (MyVedicStar.Astronomy.Reference.EclipticOfDate.PrecessionArcseconds(row.JulianDayUt) / 3600.0));

            var residual = AngleMath.NormalizeSignedDegrees(ofDate - row.LongitudeDegrees) * 3600.0;
            samples.Add(new ValidationSample(row.Body, row.EpochLabel, row.JulianDayUt, row.LongitudeDegrees, ofDate,
                residual, Math.Abs(residual)));
        }

        return samples;
    }

    /// <summary>Per-planet statistics across the grid. Descriptions over seven samples, not population statistics.</summary>
    public static IReadOnlyDictionary<string, PlanetStatistics> ByPlanet()
    {
        return Samples()
            .GroupBy(sample => sample.Body)
            .ToDictionary(
                group => group.Key,
                group =>
                {
                    var values = group.OrderBy(sample => sample.AbsoluteArcseconds).Select(sample => sample.AbsoluteArcseconds)
                        .ToArray();
                    // Nearest-rank percentile: with seven samples this is the 6th of 7 (index 6*0.95 = 5.7 -> ceil = 6).
                    var index = (int)Math.Ceiling(0.95 * values.Length) - 1;
                    return new PlanetStatistics(
                        Planet: group.Key,
                        Count: values.Length,
                        Max: values[^1],
                        Mean: values.Average(),
                        Rms: Math.Sqrt(values.Select(v => v * v).Average()),
                        P95: values[Math.Clamp(index, 0, values.Length - 1)],
                        J2000Residual: group.Single(sample => sample.JulianDayUt == 2451545.0).ResidualArcseconds);
                },
                StringComparer.Ordinal);
    }

    public sealed record ValidationFixture(
        ValidationProvenance Provenance,
        EpochGrid EpochGrid,
        string SampleSizeCaveat,
        IReadOnlyList<ValidationRow> Rows);

    public sealed record ValidationProvenance(string Service, string Endpoint, string RetrievedUtc,
        string EphemerisSource, string Query, string TimeScale, string Frame);

    public sealed record EpochGrid(string Rationale, IReadOnlyList<GridEpoch> Epochs);

    public sealed record GridEpoch(string Label, double JulianDayUt, string Role);

    public sealed record ValidationRow(string Body, string Scale, double JulianDayUt, double LongitudeDegrees,
        double LatitudeDegrees, string Frame, string EpochLabel);

    public sealed record ValidationSample(string Body, string EpochLabel, double JulianDayUt, double Reference,
        double Engine, double ResidualArcseconds, double AbsoluteArcseconds);

    public sealed record PlanetStatistics(string Planet, int Count, double Max, double Mean, double Rms, double P95,
        double J2000Residual);
}
