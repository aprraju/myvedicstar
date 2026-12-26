namespace MyVedicStar.API.Controllers;

/// <summary>Rate-limit policies the Kundali routes name and the host registers.</summary>
public static class KundaliRateLimitPolicies
{
    /// <summary>
    /// Requests that calculate or render for each call: reports, comparisons, and sections for a chosen instant or
    /// year. Limited per user by the ExpensiveAstrology limit and by how many run at once. A section asked for without
    /// an instant or year is an ordinary page load and keeps the standard limit.
    /// </summary>
    public const string Heavy = "kundali-heavy";
}

/// <summary>Marks a <see cref="KundaliRateLimitPolicies.Heavy"/> route that is an ordinary page load unless the caller
/// chooses an instant or year.</summary>
[AttributeUsage(AttributeTargets.Method)]
public sealed class OrdinaryWithoutParametersAttribute : Attribute;
