using System.Globalization;
using System.Text.RegularExpressions;
using MyVedicStar.Astronomy.Calculation;
using MyVedicStar.Kundali.Shared;

namespace MyVedicStar.Kundali.Tests.Unit;

/// <summary>
/// <see cref="SupportedDates"/> in the astronomy package is the single range authority. These checks lived in the
/// astronomy tests while that code shared this repository; the astronomy repository now scans only its own code.
/// </summary>
public sealed partial class KundaliSupportedRangeTests
{
    [Fact]
    public void Kundali_birth_dates_stay_inside_the_astronomy_range()
    {
        Assert.True(KundaliCapabilities.MinimumSupportedBirthDate.Year >= SupportedDates.MinYear);
        Assert.True(KundaliCapabilities.MaximumSupportedBirthDate.Year <= SupportedDates.MaxYear);
    }

    [Fact]
    public void No_source_file_declares_a_wider_range_than_the_astronomy_package()
    {
        // Detected by value, not spelling: "MaximumSupportedBirthDate = new(2200, 12, 31)" and "MaxYear = 2200" both count.
        var scanned = Directory.EnumerateFiles(Path.Combine(RepositoryRoot(), "src"), "*.cs", SearchOption.AllDirectories)
            .Where(path => !path.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}", StringComparison.Ordinal)
                           && !path.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}", StringComparison.Ordinal)
                           && !path.Contains($"{Path.DirectorySeparatorChar}Migrations{Path.DirectorySeparatorChar}", StringComparison.Ordinal))
            .ToArray();
        Assert.Contains(scanned, path => Path.GetFileName(path) == "KundaliCapabilities.cs");

        var offenders = scanned
            .Where(path => DeclaredMaximumYear(File.ReadAllText(path)) is int year && year > SupportedDates.MaxYear)
            .Select(Path.GetFileName)
            .ToArray();

        Assert.True(offenders.Length == 0,
            $"These files declare a range wider than SupportedDates.MaxYear ({SupportedDates.MaxYear}): {string.Join(", ", offenders)}.");
    }

    private static int? DeclaredMaximumYear(string text)
    {
        var years = MaximumBoundPattern().Matches(text)
            .Select(match => int.Parse(match.Groups["year"].Value, CultureInfo.InvariantCulture))
            .ToArray();
        return years.Length == 0 ? null : years.Max();
    }

    [GeneratedRegex(@"Maximum(?:Supported|SupportedBirth)Date\s*=\s*new\s*\(\s*(?<year>\d{4})|\bMaxYear\s*=\s*(?<year>\d{4})")]
    private static partial Regex MaximumBoundPattern();

    private static string RepositoryRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "MyVedicStar.slnx")))
            directory = directory.Parent;
        return directory?.FullName ?? throw new InvalidOperationException("MyVedicStar.slnx was not found above the test output.");
    }
}
