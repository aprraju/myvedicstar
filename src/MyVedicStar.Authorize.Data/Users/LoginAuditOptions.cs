using System.ComponentModel.DataAnnotations;

namespace MyVedicStar.Authorize.Data.Options;

/// <summary>How long the sign-in history keeps personal data.</summary>
public sealed class LoginAuditOptions
{
    public const string SectionName = "LoginAudit";

    /// <summary>Days an IP address stays with a sign-in or sign-out. The rest of the record is kept.</summary>
    [Range(1, 3650)]
    public int IpAddressRetentionDays { get; set; } = 90;
}
