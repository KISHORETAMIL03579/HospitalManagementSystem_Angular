namespace HospitalManagement.Application.Common.Security;

public sealed class CsrfSettings
{
    public const string SectionName = "CsrfSettings";
    public string Secret { get; set; } = string.Empty;
    public string? PreviousSecret { get; set; }
}
