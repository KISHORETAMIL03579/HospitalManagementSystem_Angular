using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Text.Json;
using FluentValidation;
using HospitalManagement.Api.Middleware;
using HospitalManagement.Application.Auth.DTOs;
using HospitalManagement.Application.Auth.Exceptions;
using HospitalManagement.Application.Auth.Services;
using HospitalManagement.Application.Common.Security;
using HospitalManagement.Infrastructure.Security;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Extensions.Options;

namespace HospitalManagement.Api.Controllers;

[ApiController]
[EnableRateLimiting("AuthPolicy")]
[Tags("Authentication")]
[Route("api/v1/auth")]
public class AuthController : ControllerBase
{
    private readonly IAuthService _authService;
    private readonly ILogger<AuthController> _logger;
    private readonly JwtSettings _jwtSettings;
    private readonly CookieSettings _cookieSettings;
    private readonly ICsrfTokenService? _csrfTokenService;

    public AuthController(
        IAuthService authService,
        ILogger<AuthController> logger,
        IOptions<JwtSettings>? jwtSettings = null,
        IOptions<CookieSettings>? cookieSettings = null,
        ICsrfTokenService? csrfTokenService = null)
    {
        _authService = authService;
        _logger = logger;
        _jwtSettings = jwtSettings?.Value ?? new JwtSettings();
        _cookieSettings = cookieSettings?.Value ?? new CookieSettings { RequireSecure = false, SameSite = "Lax" };
        _csrfTokenService = csrfTokenService
            ?? (!string.IsNullOrWhiteSpace(_jwtSettings.Secret)
                ? new HmacCsrfTokenService(Options.Create(_jwtSettings))
                : null);
    }

    private ICsrfTokenService ResolveCsrfTokenService() =>
        _csrfTokenService
        ?? HttpContext?.RequestServices?.GetService<ICsrfTokenService>()
        ?? throw new InvalidOperationException("ICsrfTokenService is not configured.");

    /// <summary>
    /// Issue or retrieve a CSRF double-submit token cookie bound to the current browser session
    /// </summary>
    [HttpGet("csrf-token")]
    [AllowAnonymous]
    [DisableRateLimiting]
    [ProducesResponseType(StatusCodes.Status200OK)]
    public IActionResult GetCsrfToken()
    {
        var sessionId = User?.Identity?.IsAuthenticated == true
            ? User.FindFirst(JwtRegisteredClaimNames.Sid)?.Value
            : null;
        var hasRefreshCookie = Request?.Cookies.ContainsKey(AuthSecurityDefaults.RefreshTokenCookie) == true;
        var token = EnsureXsrfCookie(sessionId, preserveBoundSessionToken: hasRefreshCookie);
        return Ok(new { csrfToken = token });
    }

    /// <summary>
    /// Inspect current session hydration status without emitting 401 for unauthenticated visitors
    /// </summary>
    [HttpGet("session")]
    [AllowAnonymous]
    [DisableRateLimiting]
    [ProducesResponseType(StatusCodes.Status200OK)]
    public async Task<IActionResult> GetSessionStatus(CancellationToken cancellationToken = default)
    {
        var canRefresh = Request?.Cookies.TryGetValue(AuthSecurityDefaults.RefreshTokenCookie, out var refreshToken) == true
            && !string.IsNullOrWhiteSpace(refreshToken);

        if (User?.Identity?.IsAuthenticated == true)
        {
            var userIdClaim = User.FindFirst(ClaimTypes.NameIdentifier)?.Value
                ?? User.FindFirst("sub")?.Value;
            var sessionId = User.FindFirst(JwtRegisteredClaimNames.Sid)?.Value;

            if (int.TryParse(userIdClaim, out var userId))
            {
                var user = await _authService.GetCurrentUserAsync(userId, cancellationToken);
                if (user is not null)
                {
                    EnsureXsrfCookie(sessionId);
                    return Ok(new { authenticated = true, canRefresh, user });
                }
            }
        }

        EnsureXsrfCookie(sessionId: null, preserveBoundSessionToken: canRefresh);
        return Ok(new { authenticated = false, canRefresh, user = (UserDto?)null });
    }

    /// <summary>
    /// Authenticate user credentials and receive JWT access token
    /// </summary>
    [HttpPost("login")]
    [AllowAnonymous]
    [ProducesResponseType(typeof(AuthResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> Login([FromBody] LoginRequest request, CancellationToken cancellationToken)
    {
        try
        {
            var response = await _authService.LoginAsync(request, cancellationToken);
            _logger.LogInformation("User '{Username}' logged in successfully.", response.User.Username);

            if (IsCookieAuthMode())
            {
                SetSessionCookies(response, rotateCsrfToken: true);
                return Ok(ToCookieSafeAuthResponse(response));
            }

            return Ok(response);
        }
        catch (AccountInactiveException ex)
        {
            return StatusCode(StatusCodes.Status403Forbidden, new { code = "ACCOUNT_INACTIVE", message = ex.Message });
        }
        catch (AccountPendingApprovalException ex)
        {
            return StatusCode(StatusCodes.Status403Forbidden, new { code = "ACCOUNT_PENDING_APPROVAL", message = ex.Message });
        }
        catch (AccountRejectedException ex)
        {
            return StatusCode(StatusCodes.Status403Forbidden, new { code = "ACCOUNT_REJECTED", message = ex.Message });
        }
        catch (KeyNotFoundException ex)
        {
            return NotFound(new { code = "ACCOUNT_NOT_FOUND", message = ex.Message, isNotRegistered = true });
        }
        catch (UnauthorizedAccessException ex)
        {
            return Unauthorized(new { code = "INVALID_CREDENTIALS", message = ex.Message });
        }
        catch (ValidationException ex)
        {
            var errors = ex.Errors
                .GroupBy(e => e.PropertyName)
                .ToDictionary(g => g.Key, g => g.Select(e => e.ErrorMessage).ToArray());

            return BadRequest(new { message = "Validation failed.", errors });
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Unexpected exception during login execution for '{Identifier}'.", request?.UsernameOrEmail);
            return StatusCode(StatusCodes.Status500InternalServerError, new { message = "An error occurred while processing login.", error = ex.Message });
        }
    }

    /// <summary>
    /// Register a new system user
    /// </summary>
    [HttpPost("register")]
    [AllowAnonymous]
    [ProducesResponseType(typeof(AuthResponse), StatusCodes.Status201Created)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> Register([FromBody] RegisterUserRequest request, CancellationToken cancellationToken)
    {
        try
        {
            var response = await _authService.RegisterAsync(request, cancellationToken);
            _logger.LogInformation("User '{Username}' registered successfully.", response.User.Username);

            if (IsCookieAuthMode())
            {
                SetSessionCookies(response, rotateCsrfToken: true);
                return CreatedAtAction(nameof(GetCurrentUser), new { }, ToCookieSafeAuthResponse(response));
            }

            return CreatedAtAction(nameof(GetCurrentUser), new { }, response);
        }
        catch (InvalidOperationException ex)
        {
            return BadRequest(new { message = ex.Message });
        }
        catch (ValidationException ex)
        {
            var errors = ex.Errors
                .GroupBy(e => e.PropertyName)
                .ToDictionary(g => g.Key, g => g.Select(e => e.ErrorMessage).ToArray());

            return BadRequest(new { message = "Validation failed.", errors });
        }
    }

    /// <summary>
    /// Obtain new JWT access token using HttpOnly refresh cookie or refresh token body
    /// </summary>
    [HttpPost("refresh")]
    [AllowAnonymous]
    [ProducesResponseType(typeof(AuthResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    public async Task<IActionResult> RefreshToken(CancellationToken cancellationToken = default)
    {
        string? cookieRefreshToken = null;
        var hasRefreshCookie = Request?.Cookies.TryGetValue(AuthSecurityDefaults.RefreshTokenCookie, out cookieRefreshToken) == true
            && !string.IsNullOrWhiteSpace(cookieRefreshToken);

        var refreshToken = hasRefreshCookie
            ? cookieRefreshToken!
            : await ReadOptionalRefreshTokenFromBodyAsync(cancellationToken);

        if (string.IsNullOrWhiteSpace(refreshToken))
        {
            if (hasRefreshCookie || IsCookieAuthMode())
            {
                ClearSessionCookies();
            }
            return Unauthorized(new { message = "Refresh token is missing." });
        }

        try
        {
            var response = await _authService.RefreshTokenAsync(refreshToken, cancellationToken);
            if (hasRefreshCookie || IsCookieAuthMode())
            {
                SetSessionCookies(response, rotateCsrfToken: false);
                return Ok(ToCookieSafeAuthResponse(response));
            }

            return Ok(response);
        }
        catch (UnauthorizedAccessException ex)
        {
            if (hasRefreshCookie || IsCookieAuthMode())
            {
                ClearSessionCookies();
            }
            return Unauthorized(new { message = ex.Message });
        }
    }

    /// <summary>
    /// Revoke current user's refresh token, blacklist active access JWT, and clear auth cookies
    /// </summary>
    [HttpPost("logout")]
    [AllowAnonymous]
    [ProducesResponseType(StatusCodes.Status200OK)]
    public async Task<IActionResult> Logout(CancellationToken cancellationToken = default)
    {
        var userIdClaim = User?.FindFirst(ClaimTypes.NameIdentifier)?.Value
            ?? User?.FindFirst("sub")?.Value;
        int? userId = int.TryParse(userIdClaim, out var parsedId) ? parsedId : null;

        var accessJti = User?.FindFirst(JwtRegisteredClaimNames.Jti)?.Value;
        var sessionId = User?.FindFirst(JwtRegisteredClaimNames.Sid)?.Value;
        DateTime? accessExpUtc = null;
        var expClaim = User?.FindFirst(JwtRegisteredClaimNames.Exp)?.Value;
        if (long.TryParse(expClaim, out var expUnix))
        {
            accessExpUtc = DateTimeOffset.FromUnixTimeSeconds(expUnix).UtcDateTime;
        }

        string? refreshToken = null;
        Request?.Cookies.TryGetValue(AuthSecurityDefaults.RefreshTokenCookie, out refreshToken);

        if (string.IsNullOrWhiteSpace(sessionId) &&
            Request?.Cookies.TryGetValue(AuthSecurityDefaults.XsrfCookie, out var xsrfCookie) == true)
        {
            var parsed = ResolveCsrfTokenService().ValidateToken(xsrfCookie);
            if (parsed.IsValid && parsed.IsSessionBound)
            {
                sessionId = parsed.SessionId;
            }
        }

        await _authService.LogoutAsync(userId, refreshToken, accessJti, accessExpUtc, sessionId, cancellationToken);
        ClearSessionCookies();

        return Ok(new { message = "Logged out successfully." });
    }

    /// <summary>
    /// Get details of the currently authenticated user
    /// </summary>
    [HttpGet("me")]
    [Authorize]
    [ProducesResponseType(typeof(UserDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    public async Task<IActionResult> GetCurrentUser(CancellationToken cancellationToken)
    {
        var userIdClaim = User.FindFirst(ClaimTypes.NameIdentifier)?.Value
            ?? User.FindFirst("sub")?.Value;

        if (int.TryParse(userIdClaim, out var userId))
        {
            var user = await _authService.GetCurrentUserAsync(userId, cancellationToken);
            if (user is not null)
            {
                if (Request?.Cookies.ContainsKey(AuthSecurityDefaults.AccessTokenCookie) == true)
                {
                    var sessionId = User.FindFirst(JwtRegisteredClaimNames.Sid)?.Value;
                    EnsureXsrfCookie(sessionId);
                }

                return Ok(user);
            }
        }

        return Unauthorized(new { message = "User not found or unauthenticated." });
    }

    /// <summary>
    /// Update profile settings of the currently authenticated user
    /// </summary>
    [HttpPut("profile")]
    [Authorize]
    [ProducesResponseType(typeof(UserDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> UpdateProfile([FromBody] UpdateProfileRequest request, CancellationToken cancellationToken)
    {
        var userIdClaim = User.FindFirst(ClaimTypes.NameIdentifier)?.Value ?? User.FindFirst("sub")?.Value;
        if (int.TryParse(userIdClaim, out var userId))
        {
            try
            {
                var updatedUser = await _authService.UpdateProfileAsync(userId, request, cancellationToken);
                return Ok(updatedUser);
            }
            catch (Exception ex)
            {
                return BadRequest(new { message = ex.Message });
            }
        }
        return Unauthorized();
    }

    /// <summary>
    /// Change password for currently authenticated user
    /// </summary>
    [HttpPost("change-password")]
    [Authorize]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> ChangePassword([FromBody] ChangePasswordRequest request, CancellationToken cancellationToken)
    {
        var userIdClaim = User.FindFirst(ClaimTypes.NameIdentifier)?.Value ?? User.FindFirst("sub")?.Value;
        if (int.TryParse(userIdClaim, out var userId))
        {
            try
            {
                await _authService.ChangePasswordAsync(userId, request, cancellationToken);
                return Ok(new { message = "Password updated successfully." });
            }
            catch (Exception ex)
            {
                return BadRequest(new { message = ex.Message });
            }
        }
        return Unauthorized();
    }

    /// <summary>
    /// Get list of active system roles with hierarchy levels and permissions
    /// </summary>
    [HttpGet("roles")]
    [AllowAnonymous]
    [ProducesResponseType(typeof(IEnumerable<RoleDto>), StatusCodes.Status200OK)]
    public async Task<IActionResult> GetRoles(CancellationToken cancellationToken)
    {
        var roles = await _authService.GetRolesAsync(cancellationToken);
        if (User?.Identity?.IsAuthenticated != true || !User.IsInRole("Admin"))
        {
            roles = roles.Where(r => !string.Equals(r.Name, "Admin", StringComparison.OrdinalIgnoreCase)).ToList();
        }
        return Ok(roles);
    }

    /// <summary>
    /// Request password reset email with secure token
    /// </summary>
    [HttpPost("forgot-password")]
    [AllowAnonymous]
    [ProducesResponseType(StatusCodes.Status200OK)]
    public async Task<IActionResult> ForgotPassword([FromBody] ForgotPasswordRequest request, CancellationToken cancellationToken)
    {
        await _authService.ForgotPasswordAsync(request, cancellationToken);
        return Ok(new { message = "If an active account is associated with this email address, password reset instructions have been dispatched." });
    }

    /// <summary>
    /// Reset password using secure email token
    /// </summary>
    [HttpPost("reset-password")]
    [AllowAnonymous]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> ResetPassword([FromBody] ResetPasswordRequest request, CancellationToken cancellationToken)
    {
        try
        {
            await _authService.ResetPasswordAsync(request, cancellationToken);
            return Ok(new { message = "Password successfully reset. You may now sign in with your new credentials." });
        }
        catch (Exception ex)
        {
            return BadRequest(new { message = ex.Message });
        }
    }

    private bool IsCookieAuthMode()
    {
        return Request is not null &&
            (string.Equals(Request.Headers[AuthSecurityDefaults.AuthModeHeader].ToString(), "cookie", StringComparison.OrdinalIgnoreCase) ||
             Request.Cookies.ContainsKey(AuthSecurityDefaults.AccessTokenCookie) ||
             Request.Cookies.ContainsKey(AuthSecurityDefaults.RefreshTokenCookie));
    }

    private static AuthResponse ToCookieSafeAuthResponse(AuthResponse response)
    {
        return new AuthResponse
        {
            Token = string.Empty,
            RefreshToken = string.Empty,
            ExpiresAt = response.ExpiresAt,
            User = response.User
        };
    }

    private void SetSessionCookies(AuthResponse response, bool rotateCsrfToken)
    {
        if (Response is null || Request is null)
        {
            return;
        }

        var isSecure = ShouldUseSecureCookies();
        var sameSite = _cookieSettings.ResolveSameSiteMode();

        Response.Cookies.Append(AuthSecurityDefaults.AccessTokenCookie, response.Token, new CookieOptions
        {
            HttpOnly = true,
            Secure = isSecure,
            SameSite = sameSite,
            Path = "/",
            Expires = new DateTimeOffset(DateTime.SpecifyKind(response.ExpiresAt, DateTimeKind.Utc))
        });

        Response.Cookies.Append(AuthSecurityDefaults.RefreshTokenCookie, response.RefreshToken, new CookieOptions
        {
            HttpOnly = true,
            Secure = isSecure,
            SameSite = sameSite,
            Path = AuthSecurityDefaults.RefreshTokenCookiePath,
            Expires = DateTimeOffset.UtcNow.AddDays(_jwtSettings.RefreshTokenExpiryDays)
        });

        if (rotateCsrfToken)
        {
            IssueXsrfCookie(response.SessionId);
        }
        else
        {
            EnsureXsrfCookie(response.SessionId);
        }
    }

    private string EnsureXsrfCookie(string? sessionId = null, bool preserveBoundSessionToken = false)
    {
        var csrfService = ResolveCsrfTokenService();
        if (Request?.Cookies.TryGetValue(AuthSecurityDefaults.XsrfCookie, out var existing) == true &&
            !string.IsNullOrWhiteSpace(existing))
        {
            if (!string.IsNullOrWhiteSpace(sessionId))
            {
                if (csrfService.ValidateToken(existing, sessionId).IsValid)
                {
                    return existing;
                }
            }
            else
            {
                var validation = csrfService.ValidateToken(existing);
                if (validation.IsValid && (!validation.IsSessionBound || preserveBoundSessionToken))
                {
                    return existing;
                }
            }
        }

        return IssueXsrfCookie(sessionId);
    }

    private string IssueXsrfCookie(string? sessionId = null)
    {
        var csrfService = ResolveCsrfTokenService();
        var token = !string.IsNullOrWhiteSpace(sessionId)
            ? csrfService.GenerateSessionToken(sessionId)
            : csrfService.GenerateAnonymousToken();

        if (Response is not null && Request is not null)
        {
            Response.Cookies.Append(AuthSecurityDefaults.XsrfCookie, token, new CookieOptions
            {
                HttpOnly = false,
                Secure = ShouldUseSecureCookies(),
                SameSite = _cookieSettings.ResolveSameSiteMode(),
                Path = "/",
                Expires = DateTimeOffset.UtcNow.AddDays(_jwtSettings.RefreshTokenExpiryDays)
            });
        }
        return token;
    }

    private void ClearSessionCookies()
    {
        if (Response is null || Request is null)
        {
            return;
        }

        var isSecure = ShouldUseSecureCookies();
        var sameSite = _cookieSettings.ResolveSameSiteMode();

        Response.Cookies.Delete(AuthSecurityDefaults.AccessTokenCookie, new CookieOptions
        {
            HttpOnly = true,
            Secure = isSecure,
            SameSite = sameSite,
            Path = "/"
        });

        Response.Cookies.Delete(AuthSecurityDefaults.RefreshTokenCookie, new CookieOptions
        {
            HttpOnly = true,
            Secure = isSecure,
            SameSite = sameSite,
            Path = AuthSecurityDefaults.RefreshTokenCookiePath
        });

        // Issue a fresh pre-login anonymous CSRF token after session termination so old session tokens remain revoked.
        IssueXsrfCookie(sessionId: null);
    }

    private bool ShouldUseSecureCookies() => _cookieSettings.RequireSecure || (Request?.IsHttps ?? false);

    private async Task<string?> ReadOptionalRefreshTokenFromBodyAsync(CancellationToken cancellationToken)
    {
        if (Request?.Body is null || Request.ContentLength is 0)
        {
            return null;
        }

        using var reader = new StreamReader(Request.Body, leaveOpen: true);
        var rawBody = await reader.ReadToEndAsync(cancellationToken);
        if (string.IsNullOrWhiteSpace(rawBody))
        {
            return null;
        }

        try
        {
            using var doc = JsonDocument.Parse(rawBody);
            if (doc.RootElement.ValueKind == JsonValueKind.String)
            {
                return doc.RootElement.GetString();
            }

            if (doc.RootElement.ValueKind == JsonValueKind.Object &&
                doc.RootElement.TryGetProperty("refreshToken", out var prop) &&
                prop.ValueKind == JsonValueKind.String)
            {
                return prop.GetString();
            }
        }
        catch (JsonException)
        {
            return rawBody.Trim('"');
        }

        return null;
    }
}
