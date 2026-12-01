namespace HospitalManagement.Application.Common.Security;

public sealed record RotatedRefreshTokenMatch(int UserId, string? SessionId);

/// <summary>
/// Persists revoked JWT access token identifiers (jti), rotated refresh token hashes, and active user session state.
/// </summary>
public interface ITokenRevocationService
{
    Task RevokeAccessTokenAsync(string jti, DateTime expiresAtUtc, int? userId = null, CancellationToken cancellationToken = default);
    Task<bool> IsAccessTokenRevokedAsync(string jti, CancellationToken cancellationToken = default);
    Task RecordRotatedRefreshTokenAsync(string refreshTokenHash, int userId, DateTime expiresAtUtc, string? sessionId = null, CancellationToken cancellationToken = default);
    Task<RotatedRefreshTokenMatch?> ConsumeRotatedRefreshTokenAsync(string refreshTokenHash, CancellationToken cancellationToken = default);

    Task<string> CreateSessionAsync(int userId, string refreshTokenHash, DateTime expiresAtUtc, DateTime? absoluteExpiresAtUtc = null, CancellationToken cancellationToken = default);
    Task<string?> RotateSessionAsync(int userId, string previousRefreshTokenHash, string newRefreshTokenHash, DateTime newExpiresAtUtc, CancellationToken cancellationToken = default);
    Task<bool> IsSessionActiveAsync(string sessionId, CancellationToken cancellationToken = default);
    Task RevokeSessionAsync(string sessionId, CancellationToken cancellationToken = default);
    Task RevokeAllUserSessionsAsync(int userId, CancellationToken cancellationToken = default);
    Task<int> CleanupExpiredAsync(CancellationToken cancellationToken = default);
}
