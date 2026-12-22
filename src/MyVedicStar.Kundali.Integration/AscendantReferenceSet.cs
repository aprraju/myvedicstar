using System.Text.Json;
using MyVedicStar.Kundali.Calculation;

namespace MyVedicStar.Kundali.Integration;

/// <summary>
/// Locates and reads the checked-in ascendant reference set (<c>astronomy/ascendant-references.json</c>) at composition
/// time, so the pure engine never touches the file system.
/// </summary>
/// <remarks>
/// <para>Resolution follows <see cref="GrahaReferences"/>: the deployment asset directory, then the application
/// directory (the file is copied into the publish output), then upward from the working directory. A missing file is an
/// <b>empty</b> set, not an error: the engine then withholds the ascendant as <c>unvalidated-reference</c>, which is the
/// honest state without references.</para>
/// <para>A file that exists but cannot be read is an error: silently treating a corrupt reference set as empty would
/// hide a broken deployment behind a withheld value.</para>
/// </remarks>
public static class AscendantReferenceSet
{
    /// <summary>File name beneath <c>astronomy/</c>.</summary>
    public const string FileName = "ascendant-references.json";

    private static readonly JsonSerializerOptions SerializerOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase
    };

    private static IReadOnlyList<AscendantReference>? _cached;

    /// <summary>The reference set for this process, loaded once.</summary>
    public static IReadOnlyList<AscendantReference> Load() => _cached ??= LoadFromCandidates(CandidateRoots());

    /// <summary>Explicit root, for tests and for a caller that already knows where the assets live.</summary>
    public static IReadOnlyList<AscendantReference> LoadFrom(string root) =>
        PathIn(root) is { } path ? Read(path) : [];

    private static IReadOnlyList<AscendantReference> LoadFromCandidates(IEnumerable<string> roots)
    {
        foreach (var root in roots)
        {
            if (PathIn(root) is { } path)
                return Read(path);
        }

        return [];
    }

    private static string? PathIn(string root)
    {
        if (string.IsNullOrWhiteSpace(root) || !Directory.Exists(root))
            return null;

        var direct = Path.Combine(root, FileName);
        if (File.Exists(direct))
            return direct;

        var nested = Path.Combine(root, "astronomy", FileName);
        return File.Exists(nested) ? nested : null;
    }

    private static IReadOnlyList<AscendantReference> Read(string path) =>
        JsonSerializer.Deserialize<List<AscendantReference>>(File.ReadAllText(path), SerializerOptions)
        ?? throw new InvalidOperationException($"Reference file '{FileName}' is empty or invalid.");

    private static IEnumerable<string> CandidateRoots()
    {
        var configured = Environment.GetEnvironmentVariable("ASTRONOMY_ASSETS_PATH");
        if (!string.IsNullOrWhiteSpace(configured))
            yield return configured;

        yield return AppContext.BaseDirectory;

        var directory = new DirectoryInfo(Directory.GetCurrentDirectory());
        while (directory is not null)
        {
            yield return directory.FullName;
            directory = directory.Parent;
        }
    }
}
