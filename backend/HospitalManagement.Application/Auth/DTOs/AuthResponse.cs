using System.Text.Json.Serialization;

namespace HospitalManagement.Application.Auth.DTOs;

public class AuthResponse
{
    public string Token { get; set; } = string.Empty;
    public string RefreshToken { get; set; } = string.Empty;
    public DateTime ExpiresAt { get; set; }
    public UserDto User { get; set; } = null!;

    [JsonIgnore]
    public string? SessionId { get; set; }
}
