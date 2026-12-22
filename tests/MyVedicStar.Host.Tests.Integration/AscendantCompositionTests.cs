using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.DependencyInjection;
using MyVedicStar.Kundali.Calculation;
using MyVedicStar.Kundali.Integration;
using MyVedicStar.VedicProfiles.Shared;
using Xunit;

namespace MyVedicStar.Host.Tests.Integration;

/// <summary>
/// The ascendant gate as the deployed host composes it: the reference file travels with the build output, the engine the
/// container builds is given it, and - under the production analytical provider - the gate opens and the ascendant is
/// published for a real chart.
/// </summary>
/// <remarks>
/// Without this a missing <c>Content</c> item or a dropped <c>AscendantReferences</c> assignment would leave every unit
/// test green (they read the file from the repository) while production silently withheld the ascendant again.
/// </remarks>
public sealed class AscendantCompositionTests
{
    [Fact]
    public void The_reference_file_is_copied_next_to_the_host_and_loads()
    {
        var references = AscendantReferenceSet.LoadFrom(AppContext.BaseDirectory);

        Assert.True(references.Count >= 10,
            "astronomy/ascendant-references.json must be in the build output; the host resolves it from there first.");
        Assert.All(references, reference => Assert.Contains("Swiss Ephemeris", reference.Source));
    }

    [Fact]
    public void The_composed_engine_publishes_a_validated_ascendant_under_the_production_provider()
    {
        using var factory = new SharedHostTests.CombinedFactory();
        using var analytical = factory.WithWebHostBuilder(builder =>
            builder.UseSetting("Astronomy:Provider", "analytical"));
        using var scope = analytical.Services.CreateScope();

        var engine = Assert.IsType<KundaliEngine>(scope.ServiceProvider.GetRequiredService<IKundaliEngine>());
        Assert.True(engine.AscendantValidation.Validated,
            $"The composed engine must reproduce its ascendant references; worst residual "
            + $"{engine.AscendantValidation.WorstResidualArcseconds} arcsec over {engine.AscendantValidation.ReferenceCount}.");

        // Bengaluru, 14 May 1990 06:45 IST. Swiss Ephemeris (Lahiri): ascendant Taurus 11°11'57".
        var result = engine.Calculate(new KundaliCalculationRequest(new DateOnly(1990, 5, 14), BirthTimeMode.Known,
            new TimeOnly(6, 45), 12.9716m, 77.5946m, "Asia/Kolkata", "Lahiri"));

        Assert.NotNull(result.SiderealAscendantLongitude);
        Assert.InRange(result.SiderealAscendantLongitude!.Value, 41.19, 41.21);
        Assert.DoesNotContain(result.Gaps, gap => gap.Path == KundaliEngine.AscendantPath);
    }
}
