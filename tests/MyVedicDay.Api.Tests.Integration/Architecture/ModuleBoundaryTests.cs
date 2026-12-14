using System.Reflection;

namespace MyVedicDay.Api.Tests.Integration.Architecture;

public sealed class ModuleBoundaryTests
{
    [Theory]
    [InlineData("MyVedicDay.Location.Business")]
    [InlineData("MyVedicDay.Localization.Business")]
    [InlineData("MyVedicDay.Traditions.Business")]
    [InlineData("MyVedicDay.Panchang.Business")]
    [InlineData("MyVedicDay.Festivals.Business")]
    [InlineData("MyVedicDay.Muhurta.Business")]
    public void Business_DoesNotReferencePersistenceIntegrationOrComposition(string name)
    {
        var references = Assembly.Load(name).GetReferencedAssemblies();
        Assert.DoesNotContain(references, reference =>
            reference.Name == "GeoNames" ||
            reference.Name!.StartsWith("Microsoft.EntityFrameworkCore", StringComparison.Ordinal) ||
            reference.Name.StartsWith("MyVedicPlatform.", StringComparison.Ordinal) ||
            reference.Name!.EndsWith(".Data", StringComparison.Ordinal) ||
            reference.Name.EndsWith(".Integration", StringComparison.Ordinal) ||
            reference.Name.Contains(".Infrastructure.", StringComparison.Ordinal));
    }
    [Theory]
    [InlineData("GeoNames.Api")]
    [InlineData("MyVedicDay.Location.Api")]
    [InlineData("MyVedicDay.Traditions.Api")]
    [InlineData("MyVedicDay.Panchang.Api")]
    [InlineData("MyVedicDay.Festivals.Api")]
    [InlineData("MyVedicDay.Muhurta.Api")]
    public void ModuleApis_DoNotReferenceImplementationsOrInjectProviders(string name)
    {
        var assembly = Assembly.Load(name);
        Assert.DoesNotContain(assembly.GetReferencedAssemblies(), reference =>
            reference.Name == "GeoNames" ||
            reference.Name!.StartsWith("Microsoft.EntityFrameworkCore", StringComparison.Ordinal) ||
            reference.Name.StartsWith("MyVedicPlatform.", StringComparison.Ordinal) ||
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
