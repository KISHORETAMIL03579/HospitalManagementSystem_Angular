namespace HospitalManagement.Api.Middleware;

public sealed class CorsSettings
{
    public const string SectionName = "Cors";
    public string[] AllowedOrigins { get; set; } = [];
}

public sealed class CookieSettings
{
    public const string SectionName = "CookieSettings";
    public bool RequireSecure { get; set; } = true;
    public string SameSite { get; set; } = "Lax";

    public SameSiteMode ResolveSameSiteMode() => SameSite.Trim().ToLowerInvariant() switch
    {
        "strict" => SameSiteMode.Strict,
        "none" => SameSiteMode.None,
        _ => SameSiteMode.Lax
    };
}
