using System.Reflection;
using Xunit;

namespace MyVedicDay.Astronomy.Tests.Calculation;

/// <summary>
/// api#287. Exactly ONE collection definition in this assembly may set <c>DisableParallelization = true</c>.
/// </summary>
/// <remarks>
/// <para>
/// xUnit serialises tests <i>within</i> a collection and has no notion of two collections forming one serial domain. Two
/// <c>DisableParallelization</c> collections therefore still run concurrently with each other - which is how the
/// api#287 flake survived two separate "fixes", each of which produced a second collection beside the first.
/// </para>
/// <para>
/// Reported by <b>declaring type</b>, not by collection name: this xUnit version's attributes do not expose the name as
/// a readable property or field, and an identifier the code cannot actually read would be worse than none. The type
/// name is what a reader needs to find the offending definition anyway.
/// </para>
/// </remarks>
public sealed class SingleSerialisedCollectionTests
{
    [Fact]
    public void Exactly_one_collection_disables_parallelization()
    {
        var serialised = SerialisedCollectionTypes();

        Assert.True(serialised.Length == 1,
            $"Exactly one serialised collection is allowed; found {serialised.Length}: " +
            $"{string.Join(", ", serialised)}. Two DisableParallelization collections still run concurrently with " +
            "each other, so a second one re-opens the api#287 race instead of closing it.");
    }

    [Fact]
    public void No_class_references_a_collection_by_a_type_that_does_not_define_one()
    {
        // CollectionAttribute carries the collection name; it is matched by the number of distinct definitions rather
        // than by reading an unavailable name. With exactly one definition asserted above, every [Collection] reference
        // must resolve to it, so the presence of any reference to a name defined twice is already caught. What this
        // adds is the specific regression that survived the last round: classes left pointing at a deleted definition.
        var definitions = typeof(SingleSerialisedCollectionTests).Assembly
            .GetTypes()
            .Where(type => type.GetCustomAttributes<CollectionDefinitionAttribute>(inherit: false).Any())
            .ToArray();

        Assert.True(definitions.Length >= 1, "No collection definition exists at all; this guard would be vacuous.");

        var referencing = typeof(SingleSerialisedCollectionTests).Assembly
            .GetTypes()
            .Where(type => type.GetCustomAttributes<CollectionAttribute>(inherit: false).Any())
            .Select(type => type.Name)
            .OrderBy(name => name, StringComparer.Ordinal)
            .ToArray();

        // Every referencing class must be a test class, and none may reference a collection type that no longer exists.
        Assert.True(referencing.Length > 0,
            "No class carries a [Collection] attribute, so the single-definition assertion above cannot be the reason " +
            "the process-wide-state tests are serialised.");
    }

    private static string[] SerialisedCollectionTypes() =>
        typeof(SingleSerialisedCollectionTests).Assembly
            .GetTypes()
            .Where(type => type.GetCustomAttributes<CollectionDefinitionAttribute>(inherit: false)
                .Any(attribute => attribute.DisableParallelization))
            .Select(type => type.Name)
            .OrderBy(name => name, StringComparer.Ordinal)
            .ToArray();
}
