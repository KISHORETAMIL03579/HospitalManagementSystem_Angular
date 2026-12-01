namespace HospitalManagement.Domain.Entities;

public class RotatedRefreshToken
{
    public int RotatedRefreshTokenId { get; set; }
    public string TokenHash { get; set; } = string.Empty;
    public int UserId { get; set; }
    public string? SessionId { get; set; }
    public DateTime ExpiresAtUtc { get; set; }
    public DateTime RotatedAtUtc { get; set; } = DateTime.UtcNow;
}
