namespace HospitalManagement.Application.Common.Security;

public class JwtSettings
{
    public const string SectionName = "JwtSettings";
    public string Secret { get; set; } = string.Empty;
    public string Issuer { get; set; } = "CareFlowHMS";
    public string Audience { get; set; } = "CareFlowHMSClient";
    public int ExpiryMinutes { get; set; } = 15;
    public int RefreshTokenExpiryDays { get; set; } = 7;
    public int AbsoluteSessionExpiryDays { get; set; } = 30;
}
