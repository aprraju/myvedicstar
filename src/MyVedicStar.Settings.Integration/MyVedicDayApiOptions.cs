using System.ComponentModel.DataAnnotations;

namespace MyVedicStar.Settings.Integration;

/// <summary>Where Star reaches the MyVedicDay API (settings section <c>MyVedicDayApi</c>).</summary>
public sealed class MyVedicDayApiOptions
{
    public const string SectionName = "MyVedicDayApi";

    /// <summary>
    /// Base address that <c>api/v1/...</c> is appended to: the gateway's <c>/myvedicday/</c> prefix in production, the
    /// local Day host in development. Must end with '/'.
    /// </summary>
    [Required]
    public Uri? BaseUrl { get; set; }

    /// <summary>
    /// Per-request timeout. The Day app scales to zero, so the first request after an idle period waits for a cold
    /// start; the default allows for that.
    /// </summary>
    [Range(typeof(TimeSpan), "00:00:01", "00:02:00")]
    public TimeSpan Timeout { get; set; } = TimeSpan.FromSeconds(30);
}
