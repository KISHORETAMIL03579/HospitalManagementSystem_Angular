namespace HospitalManagement.Domain.Entities;

public class RevokedAccessToken
{
    public int RevokedAccessTokenId { get; set; }
    public string Jti { get; set; } = string.Empty;
    public int? UserId { get; set; }
    public DateTime ExpiresAtUtc { get; set; }
    public DateTime RevokedAtUtc { get; set; } = DateTime.UtcNow;
}
