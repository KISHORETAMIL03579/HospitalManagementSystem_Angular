using System.IdentityModel.Tokens.Jwt;
using System.Security.Cryptography;
using System.Text;
using HospitalManagement.Application.Common.Security;
using HospitalManagement.Infrastructure.Security;
using Microsoft.Extensions.Options;

namespace HospitalManagement.Api.Middleware;

/// <summary>
/// Enforces Origin/Referer checks and HMAC session-bound Double-Submit Cookie CSRF validation on unsafe API requests.
/// </summary>
public class CsrfProtectionMiddleware
{
    private static readonly HashSet<string> SafeMethods = new(StringComparer.OrdinalIgnoreCase)
    {
        HttpMethods.Get,
        HttpMethods.Head,
        HttpMethods.Options,
        HttpMethods.Trace
    };

    private readonly RequestDelegate _next;
    private readonly ILogger<CsrfProtectionMiddleware> _logger;
    private readonly HashSet<string> _allowedOrigins;
    private readonly ICsrfTokenService? _csrfTokenService;

    public CsrfProtectionMiddleware(
        RequestDelegate next,
        ILogger<CsrfProtectionMiddleware> logger,
        IOptions<CorsSettings>? corsSettings = null,
        ICsrfTokenService? csrfTokenService = null)
    {
        _next = next;
        _logger = logger;
        _csrfTokenService = csrfTokenService;
        _allowedOrigins = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        if (corsSettings?.Value.AllowedOrigins is not null)
        {
            foreach (var origin in corsSettings.Value.AllowedOrigins)
            {
                var normalized = NormalizeOrigin(origin);
                if (!string.IsNullOrEmpty(normalized))
                {
                    _allowedOrigins.Add(normalized);
                }
            }
        }
    }

    public async Task InvokeAsync(HttpContext context)
    {
        var method = context.Request.Method;
        if (SafeMethods.Contains(method) || !context.Request.Path.StartsWithSegments("/api"))
        {
            await _next(context);
            return;
        }

        // Reject untrusted cross-site Origin / Referer headers when supplied by browsers.
        var requestOrigin = ExtractRequestOrigin(context.Request);
        if (!string.IsNullOrEmpty(requestOrigin) && !IsTrustedOrigin(context.Request, requestOrigin))
        {
            await RejectCsrfAsync(
                context,
                "CSRF_ORIGIN_REJECTED",
                "Untrusted request origin.",
                $"Blocked untrusted origin '{requestOrigin}'.");
            return;
        }

        var authHeader = context.Request.Headers.Authorization.ToString();
        var hasBearerHeader = authHeader.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase);

        var hasAccessCookie = context.Request.Cookies.ContainsKey(AuthSecurityDefaults.AccessTokenCookie);
        var hasRefreshCookie = context.Request.Cookies.ContainsKey(AuthSecurityDefaults.RefreshTokenCookie);
        var hasAuthCookies = hasAccessCookie || hasRefreshCookie;

        var isExplicitCookieMode = string.Equals(
            context.Request.Headers[AuthSecurityDefaults.AuthModeHeader].ToString(),
            "cookie",
            StringComparison.OrdinalIgnoreCase);

        // Enforce CSRF validation whenever session cookies are present or cookie auth mode is requested,
        // while allowing stateless Swagger/API Bearer requests that carry no session cookies.
        var requiresCsrfCheck = hasAuthCookies || (!hasBearerHeader && isExplicitCookieMode);
        if (!requiresCsrfCheck)
        {
            await _next(context);
            return;
        }

        if (!context.Request.Cookies.TryGetValue(AuthSecurityDefaults.XsrfCookie, out var cookieToken) ||
            string.IsNullOrWhiteSpace(cookieToken) ||
            !context.Request.Headers.TryGetValue(AuthSecurityDefaults.XsrfHeader, out var headerValues))
        {
            await RejectCsrfAsync(
                context,
                "CSRF_VALIDATION_FAILED",
                "Invalid or missing CSRF token.",
                "Missing CSRF cookie or header.");
            return;
        }

        var headerToken = headerValues.ToString();
        var cookieBytes = Encoding.UTF8.GetBytes(cookieToken);
        var headerBytes = Encoding.UTF8.GetBytes(headerToken);

        if (cookieBytes.Length == 0 ||
            cookieBytes.Length != headerBytes.Length ||
            !CryptographicOperations.FixedTimeEquals(cookieBytes, headerBytes))
        {
            await RejectCsrfAsync(
                context,
                "CSRF_VALIDATION_FAILED",
                "Invalid or missing CSRF token.",
                "CSRF token mismatch.");
            return;
        }

        var csrfTokenService = _csrfTokenService
            ?? context.RequestServices?.GetService<ICsrfTokenService>();
        if (csrfTokenService is null)
        {
            await RejectCsrfAsync(
                context,
                "CSRF_VALIDATION_FAILED",
                "Invalid or missing CSRF token.",
                "ICsrfTokenService is not registered.");
            return;
        }

        var authenticatedSessionId = context.User?.Identity?.IsAuthenticated == true
            ? context.User.FindFirst(JwtRegisteredClaimNames.Sid)?.Value
            : null;

        var validation = csrfTokenService.ValidateToken(headerToken, authenticatedSessionId);
        if (!validation.IsValid)
        {
            await RejectCsrfAsync(
                context,
                "CSRF_VALIDATION_FAILED",
                "Invalid or missing CSRF token.",
                validation.FailureReason ?? "CSRF token signature or session binding validation failed.");
            return;
        }

        var isRefreshWithCookie = hasRefreshCookie &&
            context.Request.Path.Equals("/api/v1/auth/refresh", StringComparison.OrdinalIgnoreCase);
        if ((hasAccessCookie || isRefreshWithCookie) && !validation.IsSessionBound)
        {
            await RejectCsrfAsync(
                context,
                "CSRF_VALIDATION_FAILED",
                "Invalid or missing CSRF token.",
                "Authenticated session requires a session-bound CSRF token.");
            return;
        }

        if (validation.IsSessionBound && !string.IsNullOrWhiteSpace(validation.SessionId))
        {
            var revocationService = context.RequestServices?.GetService<ITokenRevocationService>();
            if (revocationService is not null &&
                !await revocationService.IsSessionActiveAsync(validation.SessionId, context.RequestAborted))
            {
                await RejectCsrfAsync(
                    context,
                    "CSRF_SESSION_REVOKED",
                    "CSRF token session has expired or been revoked.",
                    $"Session '{validation.SessionId}' is inactive or revoked.");
                return;
            }
        }

        await _next(context);
    }

    private bool IsTrustedOrigin(HttpRequest request, string candidateOrigin)
    {
        if (_allowedOrigins.Contains(candidateOrigin))
        {
            return true;
        }

        if (request.Host.HasValue)
        {
            var sameOrigin = NormalizeOrigin($"{request.Scheme}://{request.Host.Value}");
            if (!string.IsNullOrEmpty(sameOrigin) &&
                string.Equals(sameOrigin, candidateOrigin, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        return false;
    }

    private static string? ExtractRequestOrigin(HttpRequest request)
    {
        var origin = request.Headers.Origin.ToString();
        if (!string.IsNullOrWhiteSpace(origin))
        {
            return NormalizeOrigin(origin);
        }

        var referer = request.Headers.Referer.ToString();
        if (!string.IsNullOrWhiteSpace(referer))
        {
            return NormalizeOrigin(referer);
        }

        return null;
    }

    private static string? NormalizeOrigin(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return null;
        }

        return Uri.TryCreate(value.Trim(), UriKind.Absolute, out var uri)
            ? uri.GetLeftPart(UriPartial.Authority).TrimEnd('/')
            : null;
    }

    private async Task RejectCsrfAsync(HttpContext context, string code, string message, string logReason)
    {
        _logger.LogWarning(
            "CSRF validation blocked {Method} {Path}: {Reason}",
            context.Request.Method,
            context.Request.Path,
            logReason);

        context.Response.StatusCode = StatusCodes.Status403Forbidden;
        context.Response.ContentType = "application/json";
        await context.Response.WriteAsJsonAsync(new
        {
            code,
            message
        });
    }
}
