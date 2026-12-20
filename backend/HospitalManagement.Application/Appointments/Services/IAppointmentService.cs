using HospitalManagement.Application.Appointments.DTOs;
using HospitalManagement.Domain.Enums;

namespace HospitalManagement.Application.Appointments.Services;

public interface IAppointmentService
{
    Task<IEnumerable<AppointmentDto>> GetAppointmentsAsync(int? patientId = null, int? doctorId = null, DateTime? date = null, CancellationToken cancellationToken = default);
    Task<PagedAppointmentsResponse> GetAppointmentsPageAsync(
        int? patientId,
        int? doctorId,
        DateTime? date,
        string? search,
        AppointmentStatus? status,
        string sortBy,
        bool descending,
        int page,
        int pageSize,
        CancellationToken cancellationToken = default);
    Task<IEnumerable<AppointmentDto>> GetAppointmentsInRangeAsync(
        DateTime startDate,
        DateTime endDate,
        int? patientId = null,
        int? doctorId = null,
        CancellationToken cancellationToken = default);
    Task<IEnumerable<AppointmentDto>> GetAppointmentsForUserAsync(int userId, CancellationToken cancellationToken = default);
    Task<int?> GetPatientIdForUserAsync(int userId, CancellationToken cancellationToken = default);
    Task<AppointmentDto?> GetAppointmentByIdAsync(int appointmentId, CancellationToken cancellationToken = default);
    Task<AppointmentDto> CreateAppointmentAsync(CreateAppointmentRequest request, CancellationToken cancellationToken = default);
    Task UpdateStatusAsync(int appointmentId, AppointmentStatus status, string? notes = null, CancellationToken cancellationToken = default);
}
