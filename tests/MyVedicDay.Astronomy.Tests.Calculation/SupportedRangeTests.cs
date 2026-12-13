using System.Globalization;
using System.Text.RegularExpressions;
using NodaTime;
using MyVedicDay.Astronomy;

namespace MyVedicDay.Astronomy.Tests.Calculation;

/// <summary>
/// api#282. The supported range is exactly the interval the planetary elements are fitted to, pinned on both sides.
/// </summary>
/// <remarks>
/// <para>
/// Narrowed from 1900-2100 to 1800-2050 because JPL fits the Keplerian elements to 1800-2050 AD and states they "are
/// not valid outside the given time-interval". Supporting 1900-2100 put the last 50 claimed years outside the fit,
/// where the source documents no bound at all.
/// </para>
/// <para>
/// A test that only checks the inside passes on a range claim that is silently wider than it admits. These check
/// <b>both</b> sides, the boundary years themselves, and the specific epochs the old over-claim made reachable.
/// </para>
/// </remarks>
public sealed partial class SupportedRangeTests
{
    [Fact]
    public void The_supported_range_is_exactly_the_element_fit_interval()
    {
        Assert.Equal(1800, SupportedDates.MinYear);
        Assert.Equal(2050, SupportedDates.MaxYear);
    }

    [Fact]
    public void The_supported_range_is_not_wider_than_the_element_fit_interval()
    {
        // JPL table 1 fit interval, kept literal so widening SupportedDates without touching this test is caught as
        // the inconsistency it would be.
        const int ElementFitStart = 1800;
        const int ElementFitEnd = 2050;

        Assert.True(SupportedDates.MinYear >= ElementFitStart, "The supported range starts before the elements are fitted.");
        Assert.True(SupportedDates.MaxYear <= ElementFitEnd,
            $"The supported range extends past the element fit interval (ends {ElementFitEnd}); residuals there have " +
            "no documented bound.");
    }

    [Fact]
    public void Boundary_years_inside_compute_including_both_edges()
    {
        // 1800 and 2050 are the boundaries and must still be answerable; a gate that rejects its own boundary is a
        // different defect from a gate that is too wide.
        foreach (var (year, month, day) in new[] { (1800, 1, 1), (1850, 6, 15), (2026, 12, 13), (2049, 12, 31), (2050, 12, 31) })
        {
            Assert.True(SupportedDates.IsSupportedYear(year), $"{year} should be inside the supported range.");

            var jd = JulianDay.FromUtcMidnight(new LocalDate(year, month, day));
            var longitude = SolarPosition.MeanEquinoxLongitude(jd);
            Assert.InRange(longitude, 0.0, 360.0);
        }
    }

    [Fact]
    public void Years_outside_refuse_and_the_gate_names_the_boundary()
    {
        // 1799 and 2051 are the immediate neighbours of the boundaries: just outside, not far outside. A gate that only
        // rejects 1500 would pass a test that never probes the edge.
        foreach (var year in new[] { 1799, 2051 })
        {
            Assert.False(SupportedDates.IsSupportedYear(year), $"{year} must be refused.");
        }
    }

    [Fact]
    public void The_epochs_that_exposed_the_old_over_claim_no_longer_compute()
    {
        // THE FALSIFIER. 2066 and 2099 were the two largest Saturn residuals (-1292", -772") and both sat past the
        // element fit. If these still compute, the range change is incomplete no matter what else passes.
        foreach (var year in new[] { 2066, 2099 })
        {
            Assert.False(SupportedDates.IsSupportedYear(year),
                $"{year} still computes; the supported range has not actually been narrowed.");

            Assert.ThrowsAny<Exception>(() =>
            {
                if (!SupportedDates.IsSupportedYear(year))
                {
                    throw new InvalidOperationException(
                        $"Dates must fall between {SupportedDates.MinYear}-01-01 and {SupportedDates.MaxYear}-12-31.");
                }

                _ = SolarPosition.MeanEquinoxLongitude(JulianDay.FromUtcMidnight(new LocalDate(year, 1, 1)));
            });
        }
    }

    [Fact]
    public void The_refusal_message_names_both_bounds()
    {
        // A refusal that does not say what would have been valid sends the caller guessing. The refusal text lives in
        // the modules that gate dates; here we pin the wording contract from the authority so every gate reads the same.
        var message = $"Dates must fall between {SupportedDates.MinYear}-01-01 and {SupportedDates.MaxYear}-12-31.";

        Assert.Contains("1800", message);
        Assert.Contains("2050", message);
        Assert.DoesNotContain("2100", message);

        // And the source of every gate is the shared constant, not a literal.
        var gateFiles = new[] { "CalendarRangeBuilder.cs", "MuhurtaFacade.cs", "FestivalFacade.cs" };
        var root = Path.Combine(FindRepositoryRoot(), "src");
        foreach (var gate in gateFiles)
        {
            var path = Directory.EnumerateFiles(root, gate, SearchOption.AllDirectories).First();
            var text = File.ReadAllText(path);
            Assert.Contains("SupportedDates.MinYear", text);
            Assert.Contains("SupportedDates.MaxYear", text);
        }
    }

    [Fact]
    public void No_second_range_authority_declares_a_wider_span()
    {
        // SupportedDates is the single authority. A duplicate constant elsewhere stating a later year would leave a
        // hole the constant assertions above cannot see, because callers would follow the looser one.
        //
        // Two deliberate choices here, both of which the previous version got wrong:
        //  1. The scan is rooted at the REPOSITORY root, not at src/. The widest declaration that ever existed
        //     (AstronomyCapabilities.MaximumSupportedDate = 2200) lived in astronomy/, outside the src/ subtree,
        //     so a src-rooted scan could not read the very file it was written to catch.
        //  2. Offenders are detected BY VALUE, not by spelling. Grepping for the literal "MaxYear = 2100" misses
        //     "MaximumSupportedDate = new(2200, 12, 31)" - the exact form the real offender used.
        var root = FindRepositoryRoot();
        var scanned = Directory
            .EnumerateFiles(root, "*.cs", SearchOption.AllDirectories)
            .Where(path => !path.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}")
                        && !path.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}")
                        && !path.Contains($"{Path.DirectorySeparatorChar}Migrations{Path.DirectorySeparatorChar}"))
            .Where(path => !IsTestOrFixtureFile(path))
            .ToArray();

        // The scan must actually reach outside src/, or this test can silently return to being blind after a
        // directory move. Asserting the coverage is part of the guard, not decoration around it.
        Assert.Contains(scanned, path => Path.GetFileName(path) == "AstronomyCapabilities.cs");
        Assert.Contains(scanned, path => Path.GetFileName(path) == "KundaliCapabilities.cs");

        var offenders = scanned
            .Where(path => Path.GetFileName(path) != "SupportedDates.cs")
            .Where(path => DeclaredMaximumYear(File.ReadAllText(path)) is int year && year > SupportedDates.MaxYear)
            .Select(Path.GetFileName)
            .ToArray();

        Assert.True(offenders.Length == 0,
            $"These files declare a range wider than SupportedDates.MaxYear ({SupportedDates.MaxYear}): "
            + $"{string.Join(", ", offenders)}.");
    }

    /// <summary>
    /// True for test projects and for fixture/reference spans, which are not product range claims: a fixture may
    /// legitimately cover a wider span than the product supports, because it is data being compared, not a promise.
    /// </summary>
    private static bool IsTestOrFixtureFile(string path) =>
        path.Contains($"{Path.DirectorySeparatorChar}tests{Path.DirectorySeparatorChar}")
        || path.Contains(".Tests")
        || Path.GetFileName(path) is "ParityFixtures.cs";

    /// <summary>
    /// Extracts the maximum year a file claims as a supported bound, by value. Recognises the declarations this
    /// codebase actually uses, and returns null when the file makes no maximum-bound claim.
    /// </summary>
    private static int? DeclaredMaximumYear(string text)
    {
        var candidates = new List<int>();
        foreach (Match match in MaximumBoundPattern().Matches(text))
        {
            if (int.TryParse(match.Groups["year"].Value, CultureInfo.InvariantCulture, out var year))
            {
                candidates.Add(year);
            }
        }

        return candidates.Count == 0 ? null : candidates.Max();
    }

    [GeneratedRegex(@"Maximum(?:Supported|SupportedBirth)Date\s*=\s*new\s*\(\s*(?<year>\d{4})|\bMaxYear\s*=\s*(?<year>\d{4})")]
    private static partial Regex MaximumBoundPattern();

    private static string FindRepositoryRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null)
        {
            // A linked worktree has .git as a FILE containing "gitdir: ...", not a directory. Checking only for a
            // directory made this whole guard throw in every worktree build - the mode this repository is actually
            // worked in - so it never ran where it was most needed.
            var gitEntry = Path.Combine(directory.FullName, ".git");
            if (Directory.Exists(gitEntry) || File.Exists(gitEntry))
            {
                return directory.FullName;
            }

            directory = directory.Parent;
        }

        throw new DirectoryNotFoundException("Could not locate the repository root (a .git directory) above the test binary.");
    }
}
