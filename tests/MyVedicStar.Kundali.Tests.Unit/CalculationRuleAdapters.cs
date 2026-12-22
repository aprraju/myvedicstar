using MyVedicStar.Kundali.Business;
using MyVedicStar.Kundali.Calculation;

namespace MyVedicStar.Kundali.Tests.Unit;

/// <summary>
/// The production dignity and divisional rules behind the business ports, for sociable tests. The Integration adapters
/// are the same one-line delegations; this project references Calculation, not Integration, so they are mirrored here
/// rather than adding a dependency on the adapter layer.
/// </summary>
internal sealed class CalculationDignityRules : IKundaliDignityRules
{
    public IReadOnlyList<string> DignityStates => PlanetaryDignity.Dignities;

    public string DignityOf(string planet, double siderealLongitude) => PlanetaryDignity.Of(planet, siderealLongitude);

    public IReadOnlyList<int> AspectedSigns(string planet, int fromSign) =>
        PlanetaryDignity.AspectedSigns(planet, fromSign);

    public bool? IsCombust(string planet, double planetLongitude, double sunLongitude, bool isRetrograde) =>
        PlanetaryDignity.IsCombust(planet, planetLongitude, sunLongitude, isRetrograde);
}

/// <inheritdoc cref="CalculationDignityRules"/>
internal sealed class CalculationDivisionalMapper : IKundaliDivisionalMapper
{
    public bool IsImplemented(int divisional) => DivisionalCharts.IsImplemented(divisional);

    public int SignIn(int divisional, double siderealLongitude) =>
        DivisionalCharts.SignIn(divisional, siderealLongitude);
}
