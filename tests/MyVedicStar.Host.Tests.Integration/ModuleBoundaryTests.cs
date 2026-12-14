using System.Reflection;

namespace MyVedicStar.Host.Tests.Integration;

/// <summary>Protects dependency inversion across Star modules.</summary>
public sealed class ModuleBoundaryTests
{
    [Theory]
    [InlineData("MyVedicStar.Authorize.Business")]
    [InlineData("MyVedicStar.Settings.Business")]
    [InlineData("MyVedicStar.Email.Business")]
    public void Business_DoesNotReferencePersistenceIntegrationOrComposition(string name)
    {
        var references = Assembly.Load(name).GetReferencedAssemblies();
        Assert.DoesNotContain(references, reference =>
            reference.Name == "GeoNames" ||
            reference.Name!.StartsWith("MyVedicPlatform.", StringComparison.Ordinal) ||
            reference.Name!.EndsWith(".Data", StringComparison.Ordinal) ||
            reference.Name.EndsWith(".Integration", StringComparison.Ordinal) ||
            reference.Name.Contains(".Infrastructure.", StringComparison.Ordinal));
    }

    /// <summary>
    /// Star calls the MyVedicDay API over HTTP for the data Day owns. No Star assembly may reference Day or GeoNames code,
    /// which lives in the aprraju/myvedicday repository.
    /// </summary>
    [Fact]
    public void No_Star_assembly_references_MyVedicDay_or_GeoNames()
    {
        var offenders = Assembly.Load("MyVedicStar.API").GetReferencedAssemblies()
            .Select(reference => reference.Name!)
            .Where(name => name.StartsWith("MyVedicStar.", StringComparison.Ordinal))
            .Append("MyVedicStar.API")
            .Distinct()
            .SelectMany(name => Assembly.Load(name).GetReferencedAssemblies().Select(reference => $"{name} -> {reference.Name}"))
            .Where(edge => edge.Contains("-> MyVedicDay.", StringComparison.Ordinal) || edge.Contains("-> GeoNames", StringComparison.Ordinal))
            .ToArray();
        Assert.Empty(offenders);
    }

    [Theory]
    [InlineData("MyVedicStar.Shared")]
    [InlineData("MyVedicStar.Authorize.Shared")]
    [InlineData("MyVedicStar.Settings.Shared")]
    [InlineData("MyVedicStar.Email.Shared")]
    public void Shared_DoesNotReferenceImplementationProjects(string name)
    {
        var references = Assembly.Load(name).GetReferencedAssemblies()
            .Select(reference => reference.Name!)
            .Where(reference => reference.StartsWith("MyVedic", StringComparison.Ordinal));
        Assert.All(references, reference => Assert.EndsWith(".Shared", reference));
    }
    [Theory]
    [InlineData("MyVedicStar.Authorize.Api")]
    [InlineData("MyVedicStar.Email.Api")]
    [InlineData("MyVedicStar.Settings.Api")]
    public void ModuleApis_DoNotReferenceImplementationsOrInjectProviders(string name)
    {
        var assembly = Assembly.Load(name);
        Assert.DoesNotContain(assembly.GetReferencedAssemblies(), reference =>
            reference.Name == "GeoNames" ||
            reference.Name!.StartsWith("MyVedicPlatform.", StringComparison.Ordinal) ||
            reference.Name!.EndsWith(".Data", StringComparison.Ordinal) ||
            reference.Name.EndsWith(".Integration", StringComparison.Ordinal) ||
            reference.Name.EndsWith(".Caching", StringComparison.Ordinal));
        var controllers = assembly.GetTypes().Where(type =>
            typeof(Microsoft.AspNetCore.Mvc.ControllerBase).IsAssignableFrom(type));
        Assert.NotEmpty(controllers);
        foreach (var parameter in controllers.SelectMany(type => type.GetConstructors())
                     .SelectMany(constructor => constructor.GetParameters()))
        {
            Assert.DoesNotContain("Provider", parameter.ParameterType.Name, StringComparison.Ordinal);
            Assert.DoesNotContain("Cache", parameter.ParameterType.Name, StringComparison.Ordinal);
            Assert.DoesNotContain("Repository", parameter.ParameterType.Name, StringComparison.Ordinal);
        }
    }
}
