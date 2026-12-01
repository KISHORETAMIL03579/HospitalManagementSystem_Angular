namespace HospitalManagement.Application.Common.Security;

public sealed record CsrfTokenValidationResult(
    bool IsValid,
    bool IsSessionBound,
    string? SessionId,
    string? FailureReason);

/// <summary>
/// Generates and verifies HMAC-SHA256 CSRF tokens bound to authentication sessions.
/// </summary>
public interface ICsrfTokenService
{
    string GenerateAnonymousToken();
    string GenerateSessionToken(string sessionId);
    CsrfTokenValidationResult ValidateToken(string? token, string? expectedSessionId = null);
}
