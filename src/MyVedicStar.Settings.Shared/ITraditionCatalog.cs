namespace MyVedicStar.Settings.Integration;

/// <summary>The tradition keys a user may choose as their default. The MyVedicDay API owns the list.</summary>
public interface ITraditionCatalog
{
    /// <summary>Tradition keys in display order.</summary>
    /// <exception cref="MyVedicStar.Shared.Exceptions.IntegrationException">The MyVedicDay API is unavailable.</exception>
    Task<IReadOnlyList<string>> GetKeysAsync(CancellationToken token);
}
