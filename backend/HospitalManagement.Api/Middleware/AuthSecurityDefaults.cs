namespace HospitalManagement.Api.Middleware;

public static class AuthSecurityDefaults
{
    public const string AccessTokenCookie = "hms_access_token";
    public const string RefreshTokenCookie = "hms_refresh_token";
    public const string RefreshTokenCookiePath = "/api/v1/auth";
    public const string XsrfCookie = "XSRF-TOKEN";
    public const string XsrfHeader = "X-XSRF-TOKEN";
    public const string AuthModeHeader = "X-Auth-Mode";
}
