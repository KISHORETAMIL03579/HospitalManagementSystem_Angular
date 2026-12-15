using FluentValidation;
using HospitalManagement.Application.Auth.DTOs;
using HospitalManagement.Application.Auth.Interfaces;
using HospitalManagement.Application.Auth.Services;
using HospitalManagement.Application.Auth.Validators;
using HospitalManagement.Application.Common.Email;
using HospitalManagement.Application.Common.Security;
using HospitalManagement.Domain.Entities;
using HospitalManagement.Domain.Enums;
using HospitalManagement.Infrastructure.Security;
using Microsoft.Extensions.Options;
using Moq;
using Xunit;

namespace HospitalManagement.Tests;

public class AuthServiceTests
{
    private readonly Mock<IUserRepository> _userRepositoryMock;
    private readonly Mock<IEmailService> _emailServiceMock;
    private readonly PasswordHasher _passwordHasher;
    private readonly JwtTokenGenerator _jwtTokenGenerator;
    private readonly LoginRequestValidator _loginValidator;
    private readonly RegisterUserRequestValidator _registerValidator;
    private readonly AuthService _authService;

    public AuthServiceTests()
    {
        _userRepositoryMock = new Mock<IUserRepository>();
        _emailServiceMock = new Mock<IEmailService>();
        _passwordHasher = new PasswordHasher();

        var jwtSettingsOptions = Options.Create(new JwtSettings
        {
            Secret = "CareFlow_Super_Secret_JWT_Signing_Key_2026_Minimum_32_Bytes!",
            Issuer = "CareFlowHMS",
            Audience = "CareFlowHMSClient",
            ExpiryMinutes = 120
        });

        _jwtTokenGenerator = new JwtTokenGenerator(jwtSettingsOptions);
        _loginValidator = new LoginRequestValidator();
        _registerValidator = new RegisterUserRequestValidator();

        _authService = new AuthService(
            _userRepositoryMock.Object,
            _passwordHasher,
            _jwtTokenGenerator,
            _emailServiceMock.Object,
            _loginValidator,
            _registerValidator);
    }

    [Fact]
    public async Task LoginAsync_WithValidCredentials_ShouldReturnJwtTokenAndUserDto()
    {
        // Arrange
        var passwordHash = _passwordHasher.HashPassword("Admin123!");
        var user = new User
        {
            UserId = 1,
            Username = "admin",
            Email = "admin@careflow.com",
            PasswordHash = passwordHash,
            FullName = "System Administrator",
            RoleId = 1,
            Role = new Role { RoleId = 1, Name = "Admin", Level = 100 },
            IsActive = true
        };

        _userRepositoryMock.Setup(r => r.GetByEmailOrUsernameAsync("admin@careflow.com", It.IsAny<CancellationToken>()))
            .ReturnsAsync(user);

        var request = new LoginRequest
        {
            UsernameOrEmail = "admin@careflow.com",
            Password = "Admin123!"
        };

        // Act
        var response = await _authService.LoginAsync(request, TestContext.Current.CancellationToken);

        // Assert
        Assert.NotNull(response);
        Assert.False(string.IsNullOrWhiteSpace(response.Token));
        Assert.Equal("admin@careflow.com", response.User.Email);
        Assert.Equal(UserRole.Admin, response.User.Role);
        _userRepositoryMock.Verify(r => r.UpdateAsync(It.IsAny<User>(), It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task LoginAsync_WithInvalidPassword_ShouldThrowUnauthorizedAccessException()
    {
        // Arrange
        var passwordHash = _passwordHasher.HashPassword("Admin123!");
        var user = new User
        {
            UserId = 1,
            Username = "admin",
            Email = "admin@careflow.com",
            PasswordHash = passwordHash,
            IsActive = true
        };

        _userRepositoryMock.Setup(r => r.GetByEmailOrUsernameAsync("admin@careflow.com", It.IsAny<CancellationToken>()))
            .ReturnsAsync(user);

        var request = new LoginRequest
        {
            UsernameOrEmail = "admin@careflow.com",
            Password = "WrongPassword!"
        };

        // Act & Assert
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => _authService.LoginAsync(request, TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task RegisterAsync_WithEmptyRequiredFields_ShouldThrowValidationException()
    {
        var request = new RegisterUserRequest();

        var ex = await Assert.ThrowsAsync<ValidationException>(() => _authService.RegisterAsync(request, TestContext.Current.CancellationToken));
        Assert.NotEmpty(ex.Errors);
    }

    [Fact]
    public async Task RegisterAsync_WithInvalidEmail_ShouldThrowValidationException()
    {
        var request = new RegisterUserRequest
        {
            Username = "johndoe",
            Email = "not-an-email",
            Password = "Password123!",
            ConfirmPassword = "Password123!",
            FullName = "John Doe",
            InvitationCode = "RECEPT-MAIN"
        };

        var ex = await Assert.ThrowsAsync<ValidationException>(() => _authService.RegisterAsync(request, TestContext.Current.CancellationToken));
        Assert.Contains(ex.Errors, e => e.PropertyName == "Email");
    }

    [Fact]
    public async Task RegisterAsync_WithPasswordMismatch_ShouldThrowValidationException()
    {
        var request = new RegisterUserRequest
        {
            Username = "johndoe",
            Email = "john@hospital.com",
            Password = "Password123!",
            ConfirmPassword = "DifferentPassword456!",
            FullName = "John Doe",
            InvitationCode = "RECEPT-MAIN"
        };

        var ex = await Assert.ThrowsAsync<ValidationException>(() => _authService.RegisterAsync(request, TestContext.Current.CancellationToken));
        Assert.Contains(ex.Errors, e => e.PropertyName == "ConfirmPassword" && e.ErrorMessage.Contains("do not match"));
    }

    [Fact]
    public async Task RegisterAsync_WithMissingOrInvalidInvitation_ShouldThrowInvalidOperationException()
    {
        var request = new RegisterUserRequest
        {
            Username = "johndoe",
            Email = "john@hospital.com",
            Password = "Password123!",
            ConfirmPassword = "Password123!",
            FullName = "John Doe",
            InvitationCode = "INVALID-CODE-XYZ"
        };

        _userRepositoryMock.Setup(r => r.GetInvitationByCodeAsync("INVALID-CODE-XYZ", It.IsAny<CancellationToken>()))
            .ReturnsAsync((InvitationCode?)null);

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => _authService.RegisterAsync(request, TestContext.Current.CancellationToken));
        Assert.Contains("Invalid or unrecognized invitation code", ex.Message);
    }

    [Fact]
    public async Task RegisterAsync_WithExpiredInvitation_ShouldThrowInvalidOperationException()
    {
        var request = new RegisterUserRequest
        {
            Username = "johndoe",
            Email = "john@hospital.com",
            Password = "Password123!",
            ConfirmPassword = "Password123!",
            FullName = "John Doe",
            InvitationCode = "EXPIRED-2025"
        };

        var expiredInvitation = new InvitationCode
        {
            Code = "EXPIRED-2025",
            ExpiresAt = DateTime.UtcNow.AddDays(-5),
            IsUsed = false
        };

        _userRepositoryMock.Setup(r => r.GetInvitationByCodeAsync("EXPIRED-2025", It.IsAny<CancellationToken>()))
            .ReturnsAsync(expiredInvitation);

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => _authService.RegisterAsync(request, TestContext.Current.CancellationToken));
        Assert.Contains("expired", ex.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task RegisterAsync_WithReusedInvitation_ShouldThrowInvalidOperationException()
    {
        var request = new RegisterUserRequest
        {
            Username = "johndoe",
            Email = "john@hospital.com",
            Password = "Password123!",
            ConfirmPassword = "Password123!",
            FullName = "John Doe",
            InvitationCode = "USED-CODE-999"
        };

        var usedInvitation = new InvitationCode
        {
            Code = "USED-CODE-999",
            ExpiresAt = DateTime.UtcNow.AddDays(10),
            IsUsed = true,
            UsedAt = DateTime.UtcNow.AddDays(-1)
        };

        _userRepositoryMock.Setup(r => r.GetInvitationByCodeAsync("USED-CODE-999", It.IsAny<CancellationToken>()))
            .ReturnsAsync(usedInvitation);

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => _authService.RegisterAsync(request, TestContext.Current.CancellationToken));
        Assert.Contains("already been used", ex.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task RegisterAsync_WhenClientSendsAdminRole_ShouldIgnoreClientRoleAndAssignInvitationRole()
    {
        var request = new RegisterUserRequest
        {
            Username = "newreceptionist",
            Email = "receptionist@hospital.com",
            Password = "Password123!",
            ConfirmPassword = "Password123!",
            FullName = "Clara Reception",
            InvitationCode = "RECEPT-MAIN",
            Role = UserRole.Admin // MALICIOUS CLIENT ATTACK
        };

        var receptionistRole = new Role
        {
            RoleId = 4,
            Name = "Receptionist",
            Level = 40
        };

        var validInvitation = new InvitationCode
        {
            InvitationCodeId = 10,
            Code = "RECEPT-MAIN",
            TargetRoleId = 4,
            TargetRole = receptionistRole,
            ExpiresAt = DateTime.UtcNow.AddDays(30),
            IsUsed = false
        };

        _userRepositoryMock.Setup(r => r.GetInvitationByCodeAsync("RECEPT-MAIN", It.IsAny<CancellationToken>()))
            .ReturnsAsync(validInvitation);

        User? capturedUser = null;
        _userRepositoryMock.Setup(r => r.AddAsync(It.IsAny<User>(), It.IsAny<CancellationToken>()))
            .Callback<User, CancellationToken>((u, ct) => capturedUser = u)
            .ReturnsAsync((User u, CancellationToken ct) => u);

        var response = await _authService.RegisterAsync(request, TestContext.Current.CancellationToken);

        Assert.NotNull(response);
        Assert.NotNull(capturedUser);
        Assert.Equal(4, capturedUser.RoleId);
        Assert.Equal("Receptionist", capturedUser.Role.Name);
        Assert.Equal(UserRole.Receptionist, response.User.Role);
        _userRepositoryMock.Verify(r => r.MarkInvitationAsUsedAsync(10, It.IsAny<int>(), It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task ForgotPasswordAsync_WithExistingUser_ShouldSaveTokenAndDispatchEmail()
    {
        var user = new User
        {
            UserId = 1,
            Email = "doctor@careflow.com",
            IsActive = true
        };

        _userRepositoryMock.Setup(r => r.GetByEmailOrUsernameAsync("doctor@careflow.com", It.IsAny<CancellationToken>()))
            .ReturnsAsync(user);

        var result = await _authService.ForgotPasswordAsync(new ForgotPasswordRequest { Email = "doctor@careflow.com" }, TestContext.Current.CancellationToken);

        Assert.True(result);
        _userRepositoryMock.Verify(r => r.SavePasswordResetTokenAsync(It.IsAny<PasswordResetToken>(), It.IsAny<CancellationToken>()), Times.Once);
        _emailServiceMock.Verify(e => e.SendPasswordResetEmailAsync("doctor@careflow.com", It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task ForgotPasswordAsync_WithNonExistentUser_ShouldReturnGenericTrueWithoutError()
    {
        _userRepositoryMock.Setup(r => r.GetByEmailOrUsernameAsync("nonexistent@careflow.com", It.IsAny<CancellationToken>()))
            .ReturnsAsync((User?)null);

        var result = await _authService.ForgotPasswordAsync(new ForgotPasswordRequest { Email = "nonexistent@careflow.com" }, TestContext.Current.CancellationToken);

        Assert.True(result);
        _userRepositoryMock.Verify(r => r.SavePasswordResetTokenAsync(It.IsAny<PasswordResetToken>(), It.IsAny<CancellationToken>()), Times.Never);
        _emailServiceMock.Verify(e => e.SendPasswordResetEmailAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task LoginAsync_ShouldStoreHashedRefreshToken_DifferentFromRawToken()
    {
        var passwordHash = _passwordHasher.HashPassword("Admin123!");
        var user = new User
        {
            UserId = 7,
            Username = "nurse1",
            Email = "nurse1@careflow.com",
            PasswordHash = passwordHash,
            FullName = "Nurse One",
            RoleId = 3,
            Role = new Role { RoleId = 3, Name = "Nurse", Level = 60 },
            IsActive = true
        };

        _userRepositoryMock.Setup(r => r.GetByEmailOrUsernameAsync("nurse1@careflow.com", It.IsAny<CancellationToken>()))
            .ReturnsAsync(user);

        var response = await _authService.LoginAsync(new LoginRequest
        {
            UsernameOrEmail = "nurse1@careflow.com",
            Password = "Admin123!"
        }, TestContext.Current.CancellationToken);

        Assert.False(string.IsNullOrWhiteSpace(response.RefreshToken));
        Assert.False(string.IsNullOrWhiteSpace(user.RefreshToken));
        Assert.NotEqual(response.RefreshToken, user.RefreshToken);
    }

    [Fact]
    public async Task RefreshTokenAsync_ShouldRotateTokenAndDetectReuse()
    {
        var revocationService = new InMemoryTokenRevocationService();
        var service = new AuthService(
            _userRepositoryMock.Object,
            _passwordHasher,
            _jwtTokenGenerator,
            _emailServiceMock.Object,
            _loginValidator,
            _registerValidator,
            tokenRevocationService: revocationService);

        var user = new User
        {
            UserId = 12,
            Username = "doctor1",
            Email = "doctor1@careflow.com",
            PasswordHash = _passwordHasher.HashPassword("Pass123!"),
            FullName = "Doctor One",
            RoleId = 3,
            Role = new Role { RoleId = 3, Name = "Doctor", Level = 80 },
            IsActive = true
        };

        var gate = new object();
        _userRepositoryMock.Setup(r => r.GetByEmailOrUsernameAsync("doctor1", It.IsAny<CancellationToken>()))
            .ReturnsAsync(user);
        _userRepositoryMock.Setup(r => r.GetByRefreshTokenAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((string hash, CancellationToken _) =>
            {
                lock (gate)
                {
                    return user.RefreshToken == hash ? user : null;
                }
            });
        _userRepositoryMock.Setup(r => r.GetTrackedByIdAsync(12, It.IsAny<CancellationToken>()))
            .ReturnsAsync(user);
        _userRepositoryMock.Setup(r => r.TryRotateRefreshTokenAsync(12, It.IsAny<string>(), It.IsAny<string>(), It.IsAny<DateTime>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((int _, string expectedHash, string newHash, DateTime newExpiry, CancellationToken _) =>
            {
                lock (gate)
                {
                    if (!user.IsActive || user.RefreshToken != expectedHash || user.RefreshTokenExpiryTime <= DateTime.UtcNow)
                    {
                        return false;
                    }
                    user.RefreshToken = newHash;
                    user.RefreshTokenExpiryTime = newExpiry;
                    return true;
                }
            });
        _userRepositoryMock.Setup(r => r.RevokeRefreshTokenAsync(12, It.IsAny<CancellationToken>()))
            .Returns((int _, CancellationToken _) =>
            {
                lock (gate)
                {
                    user.RefreshToken = null;
                    user.RefreshTokenExpiryTime = null;
                }
                return Task.CompletedTask;
            });

        var loginResponse = await service.LoginAsync(new LoginRequest { UsernameOrEmail = "doctor1", Password = "Pass123!" }, TestContext.Current.CancellationToken);
        var firstRefreshToken = loginResponse.RefreshToken;
        Assert.False(string.IsNullOrWhiteSpace(loginResponse.SessionId));

        var refreshed = await service.RefreshTokenAsync(firstRefreshToken, TestContext.Current.CancellationToken);
        Assert.NotEqual(firstRefreshToken, refreshed.RefreshToken);
        Assert.Equal(loginResponse.SessionId, refreshed.SessionId);
        Assert.True(await revocationService.IsSessionActiveAsync(loginResponse.SessionId!, TestContext.Current.CancellationToken));

        // Replaying the rotated old token should throw AND revoke the active session.
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => service.RefreshTokenAsync(firstRefreshToken, TestContext.Current.CancellationToken));
        Assert.Null(user.RefreshToken);
        Assert.Null(user.RefreshTokenExpiryTime);
        Assert.False(await revocationService.IsSessionActiveAsync(loginResponse.SessionId!, TestContext.Current.CancellationToken));

        // Even the newly rotated token is now revoked because reuse was detected.
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => service.RefreshTokenAsync(refreshed.RefreshToken, TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task RefreshTokenAsync_ConcurrentDoubleSpend_ShouldRevokeFamily()
    {
        var revocationService = new InMemoryTokenRevocationService();
        var service = new AuthService(
            _userRepositoryMock.Object,
            _passwordHasher,
            _jwtTokenGenerator,
            _emailServiceMock.Object,
            _loginValidator,
            _registerValidator,
            tokenRevocationService: revocationService);

        var user = new User
        {
            UserId = 20,
            Username = "nurse20",
            Email = "nurse20@careflow.com",
            PasswordHash = _passwordHasher.HashPassword("Pass123!"),
            FullName = "Nurse Twenty",
            RoleId = 3,
            Role = new Role { RoleId = 3, Name = "Nurse", Level = 60 },
            IsActive = true
        };

        var gate = new object();
        var swapCalls = 0;
        _userRepositoryMock.Setup(r => r.GetByEmailOrUsernameAsync("nurse20", It.IsAny<CancellationToken>()))
            .ReturnsAsync(user);
        _userRepositoryMock.Setup(r => r.GetByRefreshTokenAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((string hash, CancellationToken _) =>
            {
                lock (gate)
                {
                    return user.RefreshToken == hash ? user : null;
                }
            });
        _userRepositoryMock.Setup(r => r.TryRotateRefreshTokenAsync(20, It.IsAny<string>(), It.IsAny<string>(), It.IsAny<DateTime>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((int _, string expectedHash, string newHash, DateTime newExpiry, CancellationToken _) =>
            {
                lock (gate)
                {
                    swapCalls++;
                    if (user.RefreshToken != expectedHash)
                    {
                        return false;
                    }
                    user.RefreshToken = newHash;
                    user.RefreshTokenExpiryTime = newExpiry;
                    return true;
                }
            });
        _userRepositoryMock.Setup(r => r.RevokeRefreshTokenAsync(20, It.IsAny<CancellationToken>()))
            .Returns((int _, CancellationToken _) =>
            {
                lock (gate)
                {
                    user.RefreshToken = null;
                    user.RefreshTokenExpiryTime = null;
                }
                return Task.CompletedTask;
            });

        var login = await service.LoginAsync(new LoginRequest { UsernameOrEmail = "nurse20", Password = "Pass123!" }, TestContext.Current.CancellationToken);

        // First call rotates cleanly; second concurrent attempt holding the same stale token sees compare-and-swap failure and revokes family.
        var task1 = service.RefreshTokenAsync(login.RefreshToken, TestContext.Current.CancellationToken);
        var task2 = service.RefreshTokenAsync(login.RefreshToken, TestContext.Current.CancellationToken);

        var outcomes = await Task.WhenAll(
            task1.ContinueWith(t => t.IsCompletedSuccessfully),
            task2.ContinueWith(t => t.IsCompletedSuccessfully));

        Assert.Equal(1, outcomes.Count(success => success));
        Assert.Equal(1, outcomes.Count(success => !success));
        if (swapCalls >= 2)
        {
            Assert.Null(user.RefreshToken);
        }
    }

    [Fact]
    public async Task LogoutAsync_ShouldClearRefreshTokenAndRevokeAccessTokenJti()
    {
        var revocationService = new InMemoryTokenRevocationService();
        var service = new AuthService(
            _userRepositoryMock.Object,
            _passwordHasher,
            _jwtTokenGenerator,
            _emailServiceMock.Object,
            _loginValidator,
            _registerValidator,
            tokenRevocationService: revocationService);

        var user = new User
        {
            UserId = 15,
            Username = "reception1",
            RefreshToken = "HASHED_REFRESH",
            RefreshTokenExpiryTime = DateTime.UtcNow.AddDays(5),
            IsActive = true
        };

        _userRepositoryMock.Setup(r => r.GetTrackedByIdAsync(15, It.IsAny<CancellationToken>()))
            .ReturnsAsync(user);
        _userRepositoryMock.Setup(r => r.RevokeRefreshTokenAsync(15, It.IsAny<CancellationToken>()))
            .Callback(() =>
            {
                user.RefreshToken = null;
                user.RefreshTokenExpiryTime = null;
            })
            .Returns(Task.CompletedTask);

        await service.LogoutAsync(15, null, "jti-12345", DateTime.UtcNow.AddMinutes(15), cancellationToken: TestContext.Current.CancellationToken);

        Assert.Null(user.RefreshToken);
        Assert.Null(user.RefreshTokenExpiryTime);
        Assert.True(await revocationService.IsAccessTokenRevokedAsync("jti-12345", TestContext.Current.CancellationToken));
        _userRepositoryMock.Verify(r => r.RevokeRefreshTokenAsync(15, It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task RefreshTokenAsync_WhenAbsoluteSessionLifetimeExceeded_ShouldRejectAndRevoke()
    {
        var revocationService = new InMemoryTokenRevocationService();
        var service = new AuthService(
            _userRepositoryMock.Object,
            _passwordHasher,
            _jwtTokenGenerator,
            _emailServiceMock.Object,
            _loginValidator,
            _registerValidator,
            tokenRevocationService: revocationService);

        var rawToken = _jwtTokenGenerator.GenerateRefreshToken();
        var tokenHash = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(rawToken)));
        var user = new User
        {
            UserId = 25,
            Username = "expiredabs",
            RefreshToken = tokenHash,
            RefreshTokenExpiryTime = DateTime.UtcNow.AddDays(5),
            Role = new Role { RoleId = 3, Name = "Nurse", Level = 60 },
            IsActive = true
        };

        await revocationService.CreateSessionAsync(
            25,
            tokenHash,
            DateTime.UtcNow.AddDays(5),
            absoluteExpiresAtUtc: DateTime.UtcNow.AddSeconds(-5),
            cancellationToken: TestContext.Current.CancellationToken);

        _userRepositoryMock.Setup(r => r.GetByRefreshTokenAsync(tokenHash, It.IsAny<CancellationToken>()))
            .ReturnsAsync(user);
        _userRepositoryMock.Setup(r => r.TryRotateRefreshTokenAsync(25, tokenHash, It.IsAny<string>(), It.IsAny<DateTime>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(true);
        _userRepositoryMock.Setup(r => r.RevokeRefreshTokenAsync(25, It.IsAny<CancellationToken>()))
            .Callback(() =>
            {
                user.RefreshToken = null;
                user.RefreshTokenExpiryTime = null;
            })
            .Returns(Task.CompletedTask);

        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => service.RefreshTokenAsync(rawToken, TestContext.Current.CancellationToken));
        Assert.Null(user.RefreshToken);
    }

    [Fact]
    public async Task ChangePasswordAsync_ShouldRevokeAllActiveSessionsAndClearRefreshToken()
    {
        var revocationService = new InMemoryTokenRevocationService();
        var service = new AuthService(
            _userRepositoryMock.Object,
            _passwordHasher,
            _jwtTokenGenerator,
            _emailServiceMock.Object,
            _loginValidator,
            _registerValidator,
            tokenRevocationService: revocationService);

        var sessionId = await revocationService.CreateSessionAsync(30, "hashA", DateTime.UtcNow.AddDays(7), cancellationToken: TestContext.Current.CancellationToken);
        var user = new User
        {
            UserId = 30,
            Username = "doc30",
            PasswordHash = _passwordHasher.HashPassword("OldPass123!"),
            RefreshToken = "hashA",
            RefreshTokenExpiryTime = DateTime.UtcNow.AddDays(7),
            IsActive = true
        };

        _userRepositoryMock.Setup(r => r.GetByIdAsync(30, It.IsAny<CancellationToken>()))
            .ReturnsAsync(user);

        var changed = await service.ChangePasswordAsync(30, new ChangePasswordRequest
        {
            CurrentPassword = "OldPass123!",
            NewPassword = "NewPass456!"
        }, TestContext.Current.CancellationToken);

        Assert.True(changed);
        Assert.Null(user.RefreshToken);
        Assert.False(await revocationService.IsSessionActiveAsync(sessionId, TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task LoginAsync_WhenAccountPendingOrInactive_ShouldThrowWithoutCreatingSession()
    {
        var revocationMock = new Mock<ITokenRevocationService>();
        var service = new AuthService(
            _userRepositoryMock.Object,
            _passwordHasher,
            _jwtTokenGenerator,
            _emailServiceMock.Object,
            _loginValidator,
            _registerValidator,
            tokenRevocationService: revocationMock.Object);

        _userRepositoryMock.Setup(r => r.GetByEmailOrUsernameAsync("pending@careflow.com", It.IsAny<CancellationToken>()))
            .ReturnsAsync((User?)null);
        _userRepositoryMock.Setup(r => r.GetStaffRegistrationRequestByEmailAsync("pending@careflow.com", It.IsAny<CancellationToken>()))
            .ReturnsAsync(new StaffRegistrationRequest { Status = RegistrationStatus.Pending });

        await Assert.ThrowsAsync<HospitalManagement.Application.Auth.Exceptions.AccountPendingApprovalException>(
            () => service.LoginAsync(new LoginRequest { UsernameOrEmail = "pending@careflow.com", Password = "Pass123!" }, TestContext.Current.CancellationToken));

        revocationMock.Verify(
            r => r.CreateSessionAsync(It.IsAny<int>(), It.IsAny<string>(), It.IsAny<DateTime>(), It.IsAny<DateTime?>(), It.IsAny<CancellationToken>()),
            Times.Never);
    }
}

