using HospitalManagement.Application.Common.Security;
using HospitalManagement.Domain.Entities;
using HospitalManagement.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace HospitalManagement.Infrastructure.Security;

/// <summary>
/// SQL-backed token revocation, session tracking, and refresh-token reuse store shared across restarts and instances.
/// </summary>
public sealed class SqlTokenRevocationService : ITokenRevocationService
{
    private readonly HospitalDbContext _context;

    public SqlTokenRevocationService(HospitalDbContext context)
    {
        _context = context;
    }

    public async Task RevokeAccessTokenAsync(
        string jti,
        DateTime expiresAtUtc,
        int? userId = null,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(jti))
        {
            return;
        }

        var now = DateTime.UtcNow;
        var exists = await _context.RevokedAccessTokens
            .AsNoTracking()
            .AnyAsync(t => t.Jti == jti, cancellationToken);
        if (exists)
        {
            return;
        }

        _context.RevokedAccessTokens.Add(new RevokedAccessToken
        {
            Jti = jti,
            UserId = userId,
            ExpiresAtUtc = expiresAtUtc,
            RevokedAtUtc = now
        });

        try
        {
            await _context.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException)
        {
            // Concurrent revocation for the same jti is idempotent.
        }
    }

    public async Task<bool> IsAccessTokenRevokedAsync(string jti, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(jti))
        {
            return false;
        }

        var now = DateTime.UtcNow;
        return await _context.RevokedAccessTokens
            .AsNoTracking()
            .AnyAsync(t => t.Jti == jti && t.ExpiresAtUtc > now, cancellationToken);
    }

    public async Task RecordRotatedRefreshTokenAsync(
        string refreshTokenHash,
        int userId,
        DateTime expiresAtUtc,
        string? sessionId = null,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(refreshTokenHash))
        {
            return;
        }

        var now = DateTime.UtcNow;
        var exists = await _context.RotatedRefreshTokens
            .AsNoTracking()
            .AnyAsync(t => t.TokenHash == refreshTokenHash, cancellationToken);
        if (exists)
        {
            return;
        }

        _context.RotatedRefreshTokens.Add(new RotatedRefreshToken
        {
            TokenHash = refreshTokenHash,
            UserId = userId,
            SessionId = sessionId,
            ExpiresAtUtc = expiresAtUtc,
            RotatedAtUtc = now
        });

        try
        {
            await _context.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException)
        {
            // Concurrent insert of the same hash is harmless.
        }
    }

    public async Task<RotatedRefreshTokenMatch?> ConsumeRotatedRefreshTokenAsync(
        string refreshTokenHash,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(refreshTokenHash))
        {
            return null;
        }

        var now = DateTime.UtcNow;
        var entry = await _context.RotatedRefreshTokens
            .AsNoTracking()
            .Where(t => t.TokenHash == refreshTokenHash && t.ExpiresAtUtc > now)
            .Select(t => new { t.RotatedRefreshTokenId, t.UserId, t.SessionId })
            .FirstOrDefaultAsync(cancellationToken);

        if (entry is null)
        {
            return null;
        }

        if (_context.Database.IsRelational())
        {
            var deleted = await _context.RotatedRefreshTokens
                .Where(t => t.RotatedRefreshTokenId == entry.RotatedRefreshTokenId)
                .ExecuteDeleteAsync(cancellationToken);

            return deleted == 1 ? new RotatedRefreshTokenMatch(entry.UserId, entry.SessionId) : null;
        }

        var tracked = await _context.RotatedRefreshTokens
            .FirstOrDefaultAsync(t => t.RotatedRefreshTokenId == entry.RotatedRefreshTokenId, cancellationToken);
        if (tracked is null)
        {
            return null;
        }

        _context.RotatedRefreshTokens.Remove(tracked);
        await _context.SaveChangesAsync(cancellationToken);
        return new RotatedRefreshTokenMatch(entry.UserId, entry.SessionId);
    }

    public async Task<string> CreateSessionAsync(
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
        _context.UserSessions.Add(new UserSession
        {
            SessionId = sessionId,
            UserId = userId,
            RefreshTokenHash = refreshTokenHash,
            CreatedAtUtc = now,
            ExpiresAtUtc = cappedExpiry,
            AbsoluteExpiresAtUtc = absoluteExpiry,
            IsRevoked = false
        });

        await _context.SaveChangesAsync(cancellationToken);
        return sessionId;
    }

    public async Task<string?> RotateSessionAsync(
        int userId,
        string previousRefreshTokenHash,
        string newRefreshTokenHash,
        DateTime newExpiresAtUtc,
        CancellationToken cancellationToken = default)
    {
        var now = DateTime.UtcNow;
        var session = await _context.UserSessions
            .FirstOrDefaultAsync(s =>
                s.UserId == userId &&
                s.RefreshTokenHash == previousRefreshTokenHash &&
                !s.IsRevoked,
                cancellationToken);

        if (session is null)
        {
            return null;
        }

        if (session.ExpiresAtUtc <= now || session.AbsoluteExpiresAtUtc <= now)
        {
            session.IsRevoked = true;
            await _context.SaveChangesAsync(cancellationToken);
            return null;
        }

        session.RefreshTokenHash = newRefreshTokenHash;
        session.ExpiresAtUtc = newExpiresAtUtc <= session.AbsoluteExpiresAtUtc
            ? newExpiresAtUtc
            : session.AbsoluteExpiresAtUtc;

        await _context.SaveChangesAsync(cancellationToken);
        return session.SessionId;
    }

    public async Task<bool> IsSessionActiveAsync(string sessionId, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(sessionId))
        {
            return false;
        }

        var now = DateTime.UtcNow;
        return await _context.UserSessions
            .AsNoTracking()
            .AnyAsync(s =>
                s.SessionId == sessionId &&
                !s.IsRevoked &&
                s.ExpiresAtUtc > now &&
                s.AbsoluteExpiresAtUtc > now,
                cancellationToken);
    }

    public async Task RevokeSessionAsync(string sessionId, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(sessionId))
        {
            return;
        }

        if (_context.Database.IsRelational())
        {
            await _context.UserSessions
                .Where(s => s.SessionId == sessionId && !s.IsRevoked)
                .ExecuteUpdateAsync(setters => setters.SetProperty(s => s.IsRevoked, true), cancellationToken);
            return;
        }

        var session = await _context.UserSessions.FirstOrDefaultAsync(s => s.SessionId == sessionId, cancellationToken);
        if (session is not null)
        {
            session.IsRevoked = true;
            await _context.SaveChangesAsync(cancellationToken);
        }
    }

    public async Task RevokeAllUserSessionsAsync(int userId, CancellationToken cancellationToken = default)
    {
        if (_context.Database.IsRelational())
        {
            await _context.UserSessions
                .Where(s => s.UserId == userId && !s.IsRevoked)
                .ExecuteUpdateAsync(setters => setters.SetProperty(s => s.IsRevoked, true), cancellationToken);
            return;
        }

        var sessions = await _context.UserSessions
            .Where(s => s.UserId == userId && !s.IsRevoked)
            .ToListAsync(cancellationToken);
        foreach (var session in sessions)
        {
            session.IsRevoked = true;
        }
        await _context.SaveChangesAsync(cancellationToken);
    }

    public async Task<int> CleanupExpiredAsync(CancellationToken cancellationToken = default)
    {
        if (!_context.Database.IsRelational())
        {
            return 0;
        }

        var now = DateTime.UtcNow;
        var replayRetentionCutoff = now.AddDays(-1);
        var sessionRetentionCutoff = now.AddDays(-1);

        var deletedAccess = await _context.RevokedAccessTokens
            .Where(t => t.ExpiresAtUtc <= now)
            .ExecuteDeleteAsync(cancellationToken);

        var deletedRotated = await _context.RotatedRefreshTokens
            .Where(t => t.ExpiresAtUtc <= replayRetentionCutoff)
            .ExecuteDeleteAsync(cancellationToken);

        var deletedSessions = await _context.UserSessions
            .Where(s => s.AbsoluteExpiresAtUtc <= sessionRetentionCutoff ||
                        (s.IsRevoked && s.ExpiresAtUtc <= sessionRetentionCutoff) ||
                        s.ExpiresAtUtc <= sessionRetentionCutoff)
            .ExecuteDeleteAsync(cancellationToken);

        return deletedAccess + deletedRotated + deletedSessions;
    }
}
