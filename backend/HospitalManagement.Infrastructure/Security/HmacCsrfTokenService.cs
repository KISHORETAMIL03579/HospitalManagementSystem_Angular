using System.Security.Cryptography;
using System.Text;
using HospitalManagement.Application.Common.Security;
using Microsoft.Extensions.Options;

namespace HospitalManagement.Infrastructure.Security;

/// <summary>
/// Produces and validates HMAC-SHA256 signed CSRF tokens for pre-login and authenticated session contexts.
/// Supports zero-downtime key rotation via CsrfSettings:PreviousSecret.
/// </summary>
public sealed class HmacCsrfTokenService : ICsrfTokenService
{
    private const string AnonymousPrefix = "anon";
    private const string AuthenticatedPrefix = "auth";

    private readonly byte[] _primaryHmacKey;
    private readonly byte[]? _previousHmacKey;

    public HmacCsrfTokenService(
        IOptions<JwtSettings>? jwtSettings = null,
        IOptions<CsrfSettings>? csrfSettings = null)
    {
        var primarySecret = !string.IsNullOrWhiteSpace(csrfSettings?.Value.Secret)
            ? csrfSettings.Value.Secret
            : jwtSettings?.Value.Secret;

        if (string.IsNullOrWhiteSpace(primarySecret) || Encoding.UTF8.GetByteCount(primarySecret) < 32)
        {
            throw new InvalidOperationException(
                "CSRF HMAC signing key is missing or shorter than 32 bytes. Configure CsrfSettings:Secret or JwtSettings:Secret.");
        }

        _primaryHmacKey = DeriveSubkey(primarySecret);

        var previousSecret = csrfSettings?.Value.PreviousSecret;
        if (!string.IsNullOrWhiteSpace(previousSecret) && Encoding.UTF8.GetByteCount(previousSecret) >= 32)
        {
            _previousHmacKey = DeriveSubkey(previousSecret);
        }
    }

    public string GenerateAnonymousToken()
    {
        var nonce = Convert.ToHexString(RandomNumberGenerator.GetBytes(16));
        var payload = $"{AnonymousPrefix}.{nonce}";
        return $"{payload}.{ComputeSignature(_primaryHmacKey, payload)}";
    }

    public string GenerateSessionToken(string sessionId)
    {
        if (string.IsNullOrWhiteSpace(sessionId))
        {
            return GenerateAnonymousToken();
        }

        var sanitizedSessionId = sessionId.Trim();
        var nonce = Convert.ToHexString(RandomNumberGenerator.GetBytes(16));
        var payload = $"{AuthenticatedPrefix}.{sanitizedSessionId}.{nonce}";
        return $"{payload}.{ComputeSignature(_primaryHmacKey, payload)}";
    }

    public CsrfTokenValidationResult ValidateToken(string? token, string? expectedSessionId = null)
    {
        if (string.IsNullOrWhiteSpace(token))
        {
            return new CsrfTokenValidationResult(false, false, null, "CSRF token is missing.");
        }

        var parts = token.Split('.');
        if (parts.Length == 3 && string.Equals(parts[0], AnonymousPrefix, StringComparison.Ordinal))
        {
            var payload = $"{parts[0]}.{parts[1]}";
            if (!VerifySignature(payload, parts[2]))
            {
                return new CsrfTokenValidationResult(false, false, null, "Invalid anonymous CSRF token signature.");
            }

            if (!string.IsNullOrWhiteSpace(expectedSessionId))
            {
                return new CsrfTokenValidationResult(false, false, null, "Authenticated session requires a session-bound CSRF token.");
            }

            return new CsrfTokenValidationResult(true, false, null, null);
        }

        if (parts.Length == 4 && string.Equals(parts[0], AuthenticatedPrefix, StringComparison.Ordinal))
        {
            var sessionId = parts[1];
            var payload = $"{parts[0]}.{sessionId}.{parts[2]}";
            if (string.IsNullOrWhiteSpace(sessionId) || !VerifySignature(payload, parts[3]))
            {
                return new CsrfTokenValidationResult(false, true, sessionId, "Invalid session-bound CSRF token signature.");
            }

            if (!string.IsNullOrWhiteSpace(expectedSessionId) &&
                !string.Equals(sessionId, expectedSessionId, StringComparison.Ordinal))
            {
                return new CsrfTokenValidationResult(false, true, sessionId, "CSRF token session binding mismatch.");
            }

            return new CsrfTokenValidationResult(true, true, sessionId, null);
        }

        return new CsrfTokenValidationResult(false, false, null, "Malformed CSRF token.");
    }

    private static byte[] DeriveSubkey(string secret) =>
        SHA256.HashData(Encoding.UTF8.GetBytes($"CareFlow-CSRF-Subkey-v1:{secret}"));

    private static string ComputeSignature(byte[] key, string payload)
    {
        using var hmac = new HMACSHA256(key);
        var signature = hmac.ComputeHash(Encoding.UTF8.GetBytes(payload));
        return Base64UrlEncode(signature);
    }

    private bool VerifySignature(string payload, string candidateSignature)
    {
        if (VerifyWithKey(_primaryHmacKey, payload, candidateSignature))
        {
            return true;
        }

        return _previousHmacKey is not null && VerifyWithKey(_previousHmacKey, payload, candidateSignature);
    }

    private static bool VerifyWithKey(byte[] key, string payload, string candidateSignature)
    {
        var expectedBytes = Encoding.ASCII.GetBytes(ComputeSignature(key, payload));
        var candidateBytes = Encoding.ASCII.GetBytes(candidateSignature);
        return expectedBytes.Length == candidateBytes.Length &&
               CryptographicOperations.FixedTimeEquals(expectedBytes, candidateBytes);
    }

    private static string Base64UrlEncode(byte[] bytes) =>
        Convert.ToBase64String(bytes)
            .TrimEnd('=')
            .Replace('+', '-')
            .Replace('/', '_');
}
