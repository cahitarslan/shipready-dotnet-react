using System.ComponentModel.DataAnnotations;

namespace App.Api.Security;

/// <summary>Fixed-window limits (SR-12). Validated at startup.</summary>
public sealed class RateLimitOptions
{
    public const string SectionName = "RateLimiting";

    /// <summary>Requests per window for one signed-in user, across all their sessions and IPs.</summary>
    [Range(1, 1_000_000)]
    public int PerUserPermitLimit { get; set; } = 120;

    /// <summary>Requests per window for unauthenticated callers, per client IP.</summary>
    [Range(1, 1_000_000)]
    public int AnonymousPermitLimit { get; set; } = 60;

    /// <summary>Login and register attempts per window, per client IP (stricter).</summary>
    [Range(1, 1_000_000)]
    public int AuthPermitLimit { get; set; } = 10;

    [Range(1, 3600)]
    public int WindowSeconds { get; set; } = 60;
}
