using HospitalManagement.Application.Auth.DTOs;
using HospitalManagement.Application.Auth.Interfaces;
using HospitalManagement.Application.Common.Email;
using HospitalManagement.Application.Common.Security;
using HospitalManagement.Application.StaffRegistration.Services;
using HospitalManagement.Domain.Entities;
using HospitalManagement.Domain.Enums;
using HospitalManagement.Infrastructure.Security;
using Moq;
using Xunit;

namespace HospitalManagement.Tests;

public class StaffRegistrationServiceTests
{
    private readonly Mock<IUserRepository> _userRepositoryMock;
    private readonly Mock<IEmailService> _emailServiceMock;
    private readonly IPasswordHasher _passwordHasher;
    private readonly StaffRegistrationService _staffRegistrationService;

    public StaffRegistrationServiceTests()
    {
        _userRepositoryMock = new Mock<IUserRepository>();
        _emailServiceMock = new Mock<IEmailService>();
        _passwordHasher = new PasswordHasher();

        _staffRegistrationService = new StaffRegistrationService(
            _userRepositoryMock.Object,
            _passwordHasher,
            _emailServiceMock.Object);
    }

    [Fact]
    public async Task SubmitStaffRegistrationRequestAsync_WithValidInvitation_ShouldCreatePendingRequest()
    {
        var request = new SubmitStaffRegistrationRequest
        {
            FullName = "Dr. Sarah Jenkins",
            Email = "sarah.jenkins@hospital.com",
            Username = "sjenkins",
            Password = "Password123!",
            ConfirmPassword = "Password123!",
            InvitationCode = "DOC-CARDIO"
        };

        var docRole = new Role { RoleId = 2, Name = "Doctor", Level = 80 };
        var validInvitation = new InvitationCode { InvitationCodeId = 5, Code = "DOC-CARDIO", TargetRoleId = 2, TargetRole = docRole, ExpiresAt = DateTime.UtcNow.AddDays(10), IsUsed = false };

        _userRepositoryMock.Setup(r => r.GetInvitationByCodeAsync("DOC-CARDIO", It.IsAny<CancellationToken>())).ReturnsAsync(validInvitation);

        StaffRegistrationRequest? capturedReq = null;
        _userRepositoryMock.Setup(r => r.AddStaffRegistrationRequestAsync(It.IsAny<StaffRegistrationRequest>(), It.IsAny<CancellationToken>()))
            .Callback<StaffRegistrationRequest, CancellationToken>((s, ct) => capturedReq = s)
            .ReturnsAsync((StaffRegistrationRequest s, CancellationToken ct) => s);

        var result = await _staffRegistrationService.SubmitStaffRegistrationRequestAsync(request, TestContext.Current.CancellationToken);

        Assert.NotNull(result);
        Assert.NotNull(capturedReq);
        Assert.Equal(RegistrationStatus.Pending, capturedReq.Status);
        Assert.Equal("sarah.jenkins@hospital.com", capturedReq.Email);
        _emailServiceMock.Verify(e => e.SendRegistrationConfirmationEmailAsync("sarah.jenkins@hospital.com", "Dr. Sarah Jenkins", It.IsAny<int?>(), It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task ApproveStaffRegistrationRequestAsync_WhenRequestNotFound_ShouldThrowKeyNotFoundException()
    {
        _userRepositoryMock.Setup(r => r.GetStaffRegistrationRequestByIdAsync(999, It.IsAny<CancellationToken>()))
            .ReturnsAsync((StaffRegistrationRequest?)null);

        await Assert.ThrowsAsync<KeyNotFoundException>(() =>
            _staffRegistrationService.ApproveStaffRegistrationRequestAsync(999, 1, new ApproveStaffRequest(), TestContext.Current.CancellationToken));
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public async Task SubmitStaffRegistrationRequestAsync_WithBlankInvitation_ShouldThrowInvalidOperationException(string blankCode)
    {
        var request = new SubmitStaffRegistrationRequest
        {
            FullName = "Test Applicant",
            Email = "applicant@hospital.com",
            Username = "tapplicant",
            Password = "Password123!",
            ConfirmPassword = "Password123!",
            InvitationCode = blankCode
        };

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            _staffRegistrationService.SubmitStaffRegistrationRequestAsync(request, TestContext.Current.CancellationToken));

        Assert.Equal("Invitation code is required for staff registration.", ex.Message);
    }

    [Fact]
    public async Task SubmitStaffRegistrationRequestAsync_WithInvalidInvitation_ShouldThrowInvalidOperationException()
    {
        var request = new SubmitStaffRegistrationRequest
        {
            FullName = "Test Applicant",
            Email = "applicant@hospital.com",
            Username = "tapplicant",
            Password = "Password123!",
            ConfirmPassword = "Password123!",
            InvitationCode = "INVALID-CODE"
        };

        _userRepositoryMock.Setup(r => r.GetInvitationByCodeAsync("INVALID-CODE", It.IsAny<CancellationToken>()))
            .ReturnsAsync((InvitationCode?)null);

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            _staffRegistrationService.SubmitStaffRegistrationRequestAsync(request, TestContext.Current.CancellationToken));

        Assert.Equal("Invalid or expired invitation code.", ex.Message);
    }

    [Fact]
    public async Task SubmitStaffRegistrationRequestAsync_WithExpiredInvitation_ShouldThrowInvalidOperationException()
    {
        var request = new SubmitStaffRegistrationRequest
        {
            FullName = "Test Applicant",
            Email = "applicant@hospital.com",
            Username = "tapplicant",
            Password = "Password123!",
            ConfirmPassword = "Password123!",
            InvitationCode = "EXPIRED-CODE"
        };

        var expiredInvitation = new InvitationCode
        {
            InvitationCodeId = 8,
            Code = "EXPIRED-CODE",
            TargetRoleId = 2,
            ExpiresAt = DateTime.UtcNow.AddDays(-1),
            IsUsed = false
        };

        _userRepositoryMock.Setup(r => r.GetInvitationByCodeAsync("EXPIRED-CODE", It.IsAny<CancellationToken>()))
            .ReturnsAsync(expiredInvitation);

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            _staffRegistrationService.SubmitStaffRegistrationRequestAsync(request, TestContext.Current.CancellationToken));

        Assert.Equal("Invalid or expired invitation code.", ex.Message);
    }

    [Fact]
    public async Task SubmitStaffRegistrationRequestAsync_WithUsedInvitation_ShouldThrowInvalidOperationException()
    {
        var request = new SubmitStaffRegistrationRequest
        {
            FullName = "Test Applicant",
            Email = "applicant@hospital.com",
            Username = "tapplicant",
            Password = "Password123!",
            ConfirmPassword = "Password123!",
            InvitationCode = "USED-CODE"
        };

        var usedInvitation = new InvitationCode
        {
            InvitationCodeId = 9,
            Code = "USED-CODE",
            TargetRoleId = 2,
            ExpiresAt = DateTime.UtcNow.AddDays(5),
            IsUsed = true
        };

        _userRepositoryMock.Setup(r => r.GetInvitationByCodeAsync("USED-CODE", It.IsAny<CancellationToken>()))
            .ReturnsAsync(usedInvitation);

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            _staffRegistrationService.SubmitStaffRegistrationRequestAsync(request, TestContext.Current.CancellationToken));

        Assert.Equal("Invalid or expired invitation code.", ex.Message);
    }

    [Fact]
    public async Task SubmitStaffRegistrationRequestAsync_WithMismatchedBoundEmail_ShouldThrowInvalidOperationException()
    {
        var request = new SubmitStaffRegistrationRequest
        {
            FullName = "Test Applicant",
            Email = "wrong.email@hospital.com",
            Username = "tapplicant",
            Password = "Password123!",
            ConfirmPassword = "Password123!",
            InvitationCode = "BOUND-EMAIL"
        };

        var boundInvitation = new InvitationCode
        {
            InvitationCodeId = 10,
            Code = "BOUND-EMAIL",
            TargetRoleId = 2,
            TargetRole = new Role { RoleId = 2, Name = "Doctor", Level = 80 },
            BoundEmail = "expected@hospital.com",
            ExpiresAt = DateTime.UtcNow.AddDays(5),
            IsUsed = false
        };

        _userRepositoryMock.Setup(r => r.GetInvitationByCodeAsync("BOUND-EMAIL", It.IsAny<CancellationToken>()))
            .ReturnsAsync(boundInvitation);

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            _staffRegistrationService.SubmitStaffRegistrationRequestAsync(request, TestContext.Current.CancellationToken));

        Assert.Equal("Invitation code is restricted to a specific email address.", ex.Message);
    }

    [Fact]
    public async Task SubmitStaffRegistrationRequestAsync_WithMismatchedBoundEmployeeId_ShouldThrowInvalidOperationException()
    {
        var request = new SubmitStaffRegistrationRequest
        {
            FullName = "Test Applicant",
            Email = "applicant@hospital.com",
            Username = "tapplicant",
            EmployeeId = "EMP-99999",
            Password = "Password123!",
            ConfirmPassword = "Password123!",
            InvitationCode = "BOUND-EMP"
        };

        var boundInvitation = new InvitationCode
        {
            InvitationCodeId = 11,
            Code = "BOUND-EMP",
            TargetRoleId = 2,
            TargetRole = new Role { RoleId = 2, Name = "Doctor", Level = 80 },
            BoundEmployeeId = "EMP-00100",
            ExpiresAt = DateTime.UtcNow.AddDays(5),
            IsUsed = false
        };

        _userRepositoryMock.Setup(r => r.GetInvitationByCodeAsync("BOUND-EMP", It.IsAny<CancellationToken>()))
            .ReturnsAsync(boundInvitation);

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            _staffRegistrationService.SubmitStaffRegistrationRequestAsync(request, TestContext.Current.CancellationToken));

        Assert.Equal("Invitation code is restricted to a specific employee ID.", ex.Message);
    }

    [Fact]
    public async Task SubmitStaffRegistrationRequestAsync_WithMismatchedRequestedRole_ShouldThrowInvalidOperationException()
    {
        var request = new SubmitStaffRegistrationRequest
        {
            FullName = "Test Applicant",
            Email = "applicant@hospital.com",
            Username = "tapplicant",
            Password = "Password123!",
            ConfirmPassword = "Password123!",
            InvitationCode = "NURSE-ICU",
            RequestedRoleId = 1
        };

        var nurseInvitation = new InvitationCode
        {
            InvitationCodeId = 12,
            Code = "NURSE-ICU",
            TargetRoleId = 5,
            TargetRole = new Role { RoleId = 5, Name = "Nurse", Level = 60 },
            ExpiresAt = DateTime.UtcNow.AddDays(5),
            IsUsed = false
        };

        _userRepositoryMock.Setup(r => r.GetInvitationByCodeAsync("NURSE-ICU", It.IsAny<CancellationToken>()))
            .ReturnsAsync(nurseInvitation);

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            _staffRegistrationService.SubmitStaffRegistrationRequestAsync(request, TestContext.Current.CancellationToken));

        Assert.Equal("Invitation code is not valid for the requested role.", ex.Message);
    }
}

