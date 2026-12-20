using FluentValidation;
using HospitalManagement.Application.Appointments.DTOs;
using HospitalManagement.Application.Appointments.Interfaces;
using HospitalManagement.Application.Appointments.Services;
using HospitalManagement.Application.Appointments.Validators;
using HospitalManagement.Domain.Entities;
using HospitalManagement.Domain.Enums;
using Moq;
using Xunit;

namespace HospitalManagement.Tests;

public class AppointmentServiceTests
{
    private readonly Mock<IAppointmentRepository> _repositoryMock;
    private readonly CreateAppointmentValidator _validator;
    private readonly AppointmentService _appointmentService;

    public AppointmentServiceTests()
    {
        _repositoryMock = new Mock<IAppointmentRepository>();
        _validator = new CreateAppointmentValidator();
        _appointmentService = new AppointmentService(_repositoryMock.Object, _validator);
    }

    [Fact]
    public async Task CreateAppointmentAsync_WithAvailableSlot_ShouldBookAppointment()
    {
        // Arrange
        var request = new CreateAppointmentRequest
        {
            PatientId = 1,
            DoctorId = 2,
            AppointmentDate = DateTime.Today.AddDays(1),
            TimeSlot = "10:00:00",
            Reason = "Routine checkup"
        };

        _repositoryMock.Setup(r => r.IsSlotBookedAsync(2, DateTime.Today.AddDays(1).Date, TimeSpan.FromHours(10), It.IsAny<CancellationToken>()))
            .ReturnsAsync(false);

        _repositoryMock.Setup(r => r.AddAsync(It.IsAny<Appointment>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((Appointment a, CancellationToken _) =>
            {
                a.AppointmentId = 100;
                return a;
            });

        _repositoryMock.Setup(r => r.GetByIdAsync(100, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new Appointment
            {
                AppointmentId = 100,
                PatientId = 1,
                Patient = new Patient { PatientId = 1, FirstName = "Alice", LastName = "Smith", MedicalRecordNumber = "MRN-001" },
                DoctorId = 2,
                Doctor = new Doctor { DoctorId = 2, FirstName = "Eleanor", LastName = "Vance", Specialization = "Cardiologist" },
                AppointmentDate = DateTime.Today.AddDays(1).Date,
                TimeSlot = TimeSpan.FromHours(10),
                Status = AppointmentStatus.Confirmed,
                Reason = "Routine checkup"
            });

        // Act
        var result = await _appointmentService.CreateAppointmentAsync(request, TestContext.Current.CancellationToken);

        // Assert
        Assert.NotNull(result);
        Assert.Equal(100, result.AppointmentId);
        Assert.Equal("Alice Smith", result.PatientName);
        Assert.Equal("Dr. Eleanor Vance", result.DoctorName);
        Assert.Equal(AppointmentStatus.Confirmed, result.Status);
    }

    [Fact]
    public async Task CreateAppointmentAsync_WhenSlotAlreadyBooked_ShouldThrowInvalidOperationException()
    {
        // Arrange
        var request = new CreateAppointmentRequest
        {
            PatientId = 1,
            DoctorId = 2,
            AppointmentDate = DateTime.Today.AddDays(1),
            TimeSlot = "10:00:00",
            Reason = "Followup"
        };

        _repositoryMock.Setup(r => r.IsSlotBookedAsync(2, DateTime.Today.AddDays(1).Date, TimeSpan.FromHours(10), It.IsAny<CancellationToken>()))
            .ReturnsAsync(true);

        // Act & Assert
        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => _appointmentService.CreateAppointmentAsync(request, TestContext.Current.CancellationToken));
        Assert.Contains("already booked", ex.Message);
    }

    [Fact]
    public async Task GetAppointmentsPageAsync_ClampsPagingAndMapsResults()
    {
        var appointments = (IReadOnlyList<Appointment>)
        [
            new Appointment
            {
                AppointmentId = 12,
                AppointmentDate = DateTime.Today,
                TimeSlot = TimeSpan.FromHours(9),
                Status = AppointmentStatus.Confirmed,
                Patient = new Patient
                {
                    PatientId = 3,
                    FirstName = "Alice",
                    LastName = "Smith",
                    MedicalRecordNumber = "MRN-003"
                },
                Doctor = new Doctor
                {
                    DoctorId = 5,
                    FirstName = "Taylor",
                    LastName = "Jones",
                    Specialization = "Cardiology"
                }
            }
        ];

        _repositoryMock
            .Setup(r => r.GetPagedFilteredAsync(
                null,
                null,
                null,
                "Alice",
                AppointmentStatus.Confirmed,
                "patientname",
                true,
                1,
                100,
                It.IsAny<CancellationToken>()))
            .ReturnsAsync((appointments, 205));

        var result = await _appointmentService.GetAppointmentsPageAsync(
            null,
            null,
            null,
            "Alice",
            AppointmentStatus.Confirmed,
            "patientName",
            true,
            0,
            500,
            TestContext.Current.CancellationToken);

        Assert.Equal(1, result.Page);
        Assert.Equal(100, result.PageSize);
        Assert.Equal(205, result.TotalCount);
        Assert.Equal(3, result.TotalPages);
        Assert.Equal("Alice Smith", Assert.Single(result.Items).PatientName);
    }

    [Fact]
    public async Task GetAppointmentsInRangeAsync_NormalizesDatesAndMapsAppointments()
    {
        var startDate = new DateTime(2026, 12, 6, 15, 30, 0);
        var endDate = new DateTime(2026, 12, 13, 9, 0, 0);
        var appointment = new Appointment
        {
            AppointmentId = 12,
            PatientId = 3,
            Patient = new Patient
            {
                PatientId = 3,
                FirstName = "Alice",
                LastName = "Smith",
                MedicalRecordNumber = "MRN-003"
            },
            DoctorId = 5,
            Doctor = new Doctor
            {
                DoctorId = 5,
                FirstName = "Taylor",
                LastName = "Jones",
                Specialization = "Cardiology"
            },
            AppointmentDate = startDate.Date,
            TimeSlot = TimeSpan.FromHours(9),
            Status = AppointmentStatus.Confirmed,
            Reason = "Follow-up"
        };

        _repositoryMock
            .Setup(r => r.GetInRangeAsync(
                startDate.Date,
                endDate.Date,
                3,
                5,
                It.IsAny<CancellationToken>()))
            .ReturnsAsync(new[] { appointment });

        var result = await _appointmentService.GetAppointmentsInRangeAsync(
            startDate,
            endDate,
            3,
            5,
            TestContext.Current.CancellationToken);

        var mappedAppointment = Assert.Single(result);
        Assert.Equal(12, mappedAppointment.AppointmentId);
        Assert.Equal("Alice Smith", mappedAppointment.PatientName);
        _repositoryMock.Verify(r => r.GetInRangeAsync(
            startDate.Date,
            endDate.Date,
            3,
            5,
            It.IsAny<CancellationToken>()), Times.Once);
    }
}
