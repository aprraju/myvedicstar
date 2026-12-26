namespace MyVedicStar.API.Contracts;

/// <summary>Several sections of one Kundali in one answer.</summary>
/// <param name="Sections">Each requested section that could be read, under the name it was requested by. The value is
/// exactly what the section's own route returns.</param>
/// <param name="Failed">Requested sections that could not be read this time. Read them from their own route, which
/// gives the reason.</param>
public sealed record KundaliSectionBundleResponse(
    IReadOnlyDictionary<string, object> Sections,
    IReadOnlyList<string> Failed);
