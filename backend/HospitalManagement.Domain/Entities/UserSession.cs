namespace HospitalManagement.Domain.Entities;

public class UserSession
{
    public int UserSessionId { get; set; }
    public string SessionId { get; set; } = string.Empty;
    public int UserId { get; set; }
    public string RefreshTokenHash { get; set; } = string.Empty;
    public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;
    public DateTime ExpiresAtUtc { get; set; }
    public DateTime AbsoluteExpiresAtUtc { get; set; }
    public bool IsRevoked { get; set; }
}
