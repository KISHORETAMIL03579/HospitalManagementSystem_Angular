using System.Collections.Concurrent;
using HospitalManagement.Application.Common.Security;

namespace HospitalManagement.Infrastructure.Security;

/// <summary>
/// Thread-safe in-memory store intended for unit tests; production deployments use SqlTokenRevocationService.
/// </summary>
public sealed class InMemoryTokenRevocationService : ITokenRevocationService
{
    private sealed class SessionRecord
    {
        public int UserId { get; init; }
        public string RefreshTokenHash { get; set; } = string.Empty;
        public DateTime ExpiresAtUtc { get; set; }
        public DateTime AbsoluteExpiresAtUtc { get; init; }
        public bool IsRevoked { get; set; }
    }

    private readonly ConcurrentDictionary<string, DateTime> _revokedAccessTokens = new(StringComparer.Ordinal);
    private readonly ConcurrentDictionary<string, (int UserId, string? SessionId, DateTime ExpiresAtUtc)> _rotatedRefreshTokens = new(StringComparer.Ordinal);
    private readonly ConcurrentDictionary<string, SessionRecord> _sessions = new(StringComparer.Ordinal);

    public Task RevokeAccessTokenAsync(string jti, DateTime expiresAtUtc, int? userId = null, CancellationToken cancellationToken = default)
    {
        if (!string.IsNullOrWhiteSpace(jti))
        {
            _revokedAccessTokens[jti] = expiresAtUtc;
        }

        return Task.CompletedTask;
    }

    public Task<bool> IsAccessTokenRevokedAsync(string jti, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(jti))
        {
            return Task.FromResult(false);
        }

        if (_revokedAccessTokens.TryGetValue(jti, out var expiresAtUtc))
        {
            if (expiresAtUtc > DateTime.UtcNow)
            {
                return Task.FromResult(true);
            }

            _revokedAccessTokens.TryRemove(jti, out _);
        }

        return Task.FromResult(false);
    }

    public Task RecordRotatedRefreshTokenAsync(
        string refreshTokenHash,
        int userId,
        DateTime expiresAtUtc,
        string? sessionId = null,
        CancellationToken cancellationToken = default)
    {
        if (!string.IsNullOrWhiteSpace(refreshTokenHash))
        {
            _rotatedRefreshTokens[refreshTokenHash] = (userId, sessionId, expiresAtUtc);
        }

        return Task.CompletedTask;
    }

    public Task<RotatedRefreshTokenMatch?> ConsumeRotatedRefreshTokenAsync(string refreshTokenHash, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(refreshTokenHash))
        {
            return Task.FromResult<RotatedRefreshTokenMatch?>(null);
        }

        if (_rotatedRefreshTokens.TryRemove(refreshTokenHash, out var entry) && entry.ExpiresAtUtc > DateTime.UtcNow)
        {
            return Task.FromResult<RotatedRefreshTokenMatch?>(new RotatedRefreshTokenMatch(entry.UserId, entry.SessionId));
        }

        return Task.FromResult<RotatedRefreshTokenMatch?>(null);
    }

    public Task<string> CreateSessionAsync(
        int userId,
        string refreshTokenHash,
        DateTime expiresAtUtc,
        DateTime? absoluteExpiresAtUtc = null,
        CancellationToken cancellationToken = default)
    {
        var now = DateTime.UtcNow;
        var absoluteExpiry = absoluteExpiresAtUtc ?? now.AddDays(30);
        var cappedExpiry = expiresAtUtc <= absoluteExpiry ? expiresAtUtc : absoluteExpiry;

        var sessionId = Guid.NewGuid().ToString("N");
        _sessions[sessionId] = new SessionRecord
        {
            UserId = userId,
            RefreshTokenHash = refreshTokenHash,
            ExpiresAtUtc = cappedExpiry,
            AbsoluteExpiresAtUtc = absoluteExpiry,
            IsRevoked = false
        };

        return Task.FromResult(sessionId);
    }

    public Task<string?> RotateSessionAsync(
        int userId,
        string previousRefreshTokenHash,
        string newRefreshTokenHash,
        DateTime newExpiresAtUtc,
        CancellationToken cancellationToken = default)
    {
        var now = DateTime.UtcNow;
        foreach (var pair in _sessions)
        {
            var rec = pair.Value;
            if (rec.UserId == userId &&
                rec.RefreshTokenHash == previousRefreshTokenHash &&
                !rec.IsRevoked)
            {
                if (rec.ExpiresAtUtc <= now || rec.AbsoluteExpiresAtUtc <= now)
                {
                    rec.IsRevoked = true;
                    return Task.FromResult<string?>(null);
                }

                rec.RefreshTokenHash = newRefreshTokenHash;
                rec.ExpiresAtUtc = newExpiresAtUtc <= rec.AbsoluteExpiresAtUtc ? newExpiresAtUtc : rec.AbsoluteExpiresAtUtc;
                return Task.FromResult<string?>(pair.Key);
            }
        }

        return Task.FromResult<string?>(null);
    }

    public Task<bool> IsSessionActiveAsync(string sessionId, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(sessionId))
        {
            return Task.FromResult(false);
        }

        var now = DateTime.UtcNow;
        return Task.FromResult(
            _sessions.TryGetValue(sessionId, out var rec) &&
            !rec.IsRevoked &&
            rec.ExpiresAtUtc > now &&
            rec.AbsoluteExpiresAtUtc > now);
    }

    public Task RevokeSessionAsync(string sessionId, CancellationToken cancellationToken = default)
    {
        if (!string.IsNullOrWhiteSpace(sessionId) && _sessions.TryGetValue(sessionId, out var rec))
        {
            rec.IsRevoked = true;
        }

        return Task.CompletedTask;
    }

    public Task RevokeAllUserSessionsAsync(int userId, CancellationToken cancellationToken = default)
    {
        foreach (var pair in _sessions)
        {
            if (pair.Value.UserId == userId)
            {
                pair.Value.IsRevoked = true;
            }
        }

        return Task.CompletedTask;
    }

    public Task<int> CleanupExpiredAsync(CancellationToken cancellationToken = default)
    {
        var now = DateTime.UtcNow;
        var removed = 0;

        foreach (var entry in _revokedAccessTokens)
        {
            if (entry.Value <= now && _revokedAccessTokens.TryRemove(entry.Key, out _))
            {
                removed++;
            }
        }

        foreach (var entry in _rotatedRefreshTokens)
        {
            if (entry.Value.ExpiresAtUtc <= now && _rotatedRefreshTokens.TryRemove(entry.Key, out _))
            {
                removed++;
            }
        }

        foreach (var entry in _sessions)
        {
            if ((entry.Value.AbsoluteExpiresAtUtc <= now || entry.Value.ExpiresAtUtc <= now) &&
                _sessions.TryRemove(entry.Key, out _))
            {
                removed++;
            }
        }

        return Task.FromResult(removed);
    }
}
