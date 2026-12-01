using HospitalManagement.Domain.Entities;

namespace HospitalManagement.Application.Common.Security;

public interface IJwtTokenGenerator
{
    string GenerateToken(User user);
    string GenerateToken(User user, string? sessionId) => GenerateToken(user);
    string GenerateRefreshToken();
    int AccessTokenExpiryMinutes => 15;
    int RefreshTokenExpiryDays => 7;
    int AbsoluteSessionExpiryDays => 30;
}
