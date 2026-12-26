namespace MyVedicStar.Kundali.Business;

/// <summary>
/// Where each cell of a chart lies, in a square of 100 by 100 with the origin at the top left: the same geometry the web
/// app draws (<c>packages/kundali-model/src/chart-layout.ts</c>), so a report looks like the page.
/// </summary>
internal static class KundaliReportChartLayout
{
    public const string NorthIndian = "north-indian";
    public const string SouthIndian = "south-indian";
    public const string EastIndian = "east-indian";

    /// <summary>One cell: its outline and the point its text is centred on.</summary>
    /// <param name="Number">The house (North Indian) or the sign, Aries = 1 (South and East Indian).</param>
    public sealed record Cell(int Number, IReadOnlyList<(float X, float Y)> Points)
    {
        public float X { get; } = Points.Average(point => point.X);
        public float Y { get; } = Points.Average(point => point.Y);
    }

    private static readonly Cell[] North =
    [
        new(1, [(50, 0), (75, 25), (50, 50), (25, 25)]), new(2, [(0, 0), (50, 0), (25, 25)]),
        new(3, [(0, 0), (25, 25), (0, 50)]), new(4, [(0, 50), (25, 25), (50, 50), (25, 75)]),
        new(5, [(0, 50), (25, 75), (0, 100)]), new(6, [(0, 100), (25, 75), (50, 100)]),
        new(7, [(50, 100), (25, 75), (50, 50), (75, 75)]), new(8, [(50, 100), (75, 75), (100, 100)]),
        new(9, [(100, 100), (75, 75), (100, 50)]), new(10, [(100, 50), (75, 75), (50, 50), (75, 25)]),
        new(11, [(100, 50), (75, 25), (100, 0)]), new(12, [(100, 0), (75, 25), (50, 0)]),
    ];

    /// <summary>The signs fixed around a 4 by 4 grid, Pisces at the top left, clockwise.</summary>
    private static readonly Cell[] South = new[]
        {
            (1, 0), (2, 0), (3, 0), (3, 1), (3, 2), (3, 3), (2, 3), (1, 3), (0, 3), (0, 2), (0, 1), (0, 0)
        }
        .Select((cell, sign) => Box(sign + 1, cell.Item1 * 25f, cell.Item2 * 25f, 25f)).ToArray();

    private const float T = 33.33f;
    private const float U = 100f - T;

    /// <summary>The signs fixed in a 3 by 3 grid with halved corners, Aries at the top, anticlockwise.</summary>
    private static readonly Cell[] East =
    [
        new(1, [(T, 0), (U, 0), (U, T), (T, T)]), new(2, [(0, 0), (T, 0), (T, T)]), new(3, [(0, 0), (T, T), (0, T)]),
        new(4, [(0, T), (T, T), (T, U), (0, U)]), new(5, [(0, U), (T, U), (0, 100)]),
        new(6, [(T, U), (T, 100), (0, 100)]), new(7, [(T, U), (U, U), (U, 100), (T, 100)]),
        new(8, [(U, U), (U, 100), (100, 100)]), new(9, [(U, U), (100, U), (100, 100)]),
        new(10, [(U, T), (100, T), (100, U), (U, U)]), new(11, [(U, T), (100, T), (100, 0)]),
        new(12, [(U, 0), (100, 0), (U, T)]),
    ];

    /// <summary>The cells of a style; an unknown one gets the default, South Indian.</summary>
    public static IReadOnlyList<Cell> For(string style) => style switch
    {
        NorthIndian => North,
        EastIndian => East,
        _ => South
    };

    private static Cell Box(int number, float x, float y, float size) =>
        new(number, [(x, y), (x + size, y), (x + size, y + size), (x, y + size)]);
}
