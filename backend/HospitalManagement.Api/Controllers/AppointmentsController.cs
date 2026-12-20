using FluentValidation;
using HospitalManagement.Application.Appointments.DTOs;
using HospitalManagement.Application.Appointments.Services;
using HospitalManagement.Domain.Enums;
using Microsoft.AspNetCore.Mvc;

using Microsoft.AspNetCore.Authorization;

namespace HospitalManagement.Api.Controllers;

[ApiController]
[Authorize]
[Tags("Appointments")]
[Route("api/v1/appointments")]
public class AppointmentsController : ControllerBase
{
    private readonly IAppointmentService _appointmentService;
    private readonly ILogger<AppointmentsController> _logger;

    public AppointmentsController(IAppointmentService appointmentService, ILogger<AppointmentsController> logger)
    {
        _appointmentService = appointmentService;
        _logger = logger;
    }

    /// <summary>
    /// Get list of appointments with optional filters (staff gets filtered records, patients get their own appointments based on userId)
    /// </summary>
    [HttpGet]
    [Authorize]
    [ProducesResponseType(typeof(IEnumerable<AppointmentDto>), StatusCodes.Status200OK)]
    public async Task<IActionResult> GetAppointments(
        [FromQuery] int? patientId,
        [FromQuery] int? doctorId,
        [FromQuery] DateTime? date,
        CancellationToken cancellationToken = default)
    {
        var isStaff = User.IsInRole("Admin") || User.IsInRole("HospitalManager") ||
                      User.IsInRole("Doctor") || User.IsInRole("Nurse") ||
                      User.IsInRole("Receptionist") || User.IsInRole("Pharmacist") ||
                      User.IsInRole("LabTechnician");

        if (isStaff)
        {
            var appointments = await _appointmentService.GetAppointmentsAsync(patientId, doctorId, date, cancellationToken);
            return Ok(appointments);
        }

        // For Patient role (or any patient user): automatically retrieve their own appointments based on userId!
        var userIdClaim = User.FindFirst(System.Security.Claims.ClaimTypes.NameIdentifier)?.Value
            ?? User.FindFirst("sub")?.Value;
        if (int.TryParse(userIdClaim, out var userId))
        {
            var myAppointments = await _appointmentService.GetAppointmentsForUserAsync(userId, cancellationToken);
            return Ok(myAppointments);
        }

        return Forbid();
    }

    /// <summary>
    /// Search and page appointments for the appointment table.
    /// </summary>
    [HttpGet("paged")]
    [ProducesResponseType(typeof(PagedAppointmentsResponse), StatusCodes.Status200OK)]
    public async Task<IActionResult> GetPagedAppointments(
        [FromQuery] int? patientId,
        [FromQuery] int? doctorId,
        [FromQuery] DateTime? date,
        [FromQuery] string? search,
        [FromQuery] AppointmentStatus? status,
        [FromQuery] string sortBy = "appointmentDate",
        [FromQuery] string sortOrder = "desc",
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 10,
        CancellationToken cancellationToken = default)
    {
        var isStaff = User.IsInRole("Admin") || User.IsInRole("HospitalManager") ||
                      User.IsInRole("Doctor") || User.IsInRole("Nurse") ||
                      User.IsInRole("Receptionist") || User.IsInRole("Pharmacist") ||
                      User.IsInRole("LabTechnician");

        if (!isStaff)
        {
            var userIdClaim = User.FindFirst(System.Security.Claims.ClaimTypes.NameIdentifier)?.Value
                ?? User.FindFirst("sub")?.Value;
            if (!int.TryParse(userIdClaim, out var userId))
            {
                return Forbid();
            }

            patientId = await _appointmentService.GetPatientIdForUserAsync(
                userId,
                cancellationToken);
            if (!patientId.HasValue)
            {
                var normalizedPage = Math.Max(1, page);
                var normalizedPageSize = Math.Clamp(pageSize, 1, 100);
                return Ok(new PagedAppointmentsResponse
                {
                    Page = normalizedPage,
                    PageSize = normalizedPageSize
                });
            }
        }

        var result = await _appointmentService.GetAppointmentsPageAsync(
            patientId,
            doctorId,
            date,
            search,
            status,
            sortBy,
            string.Equals(sortOrder, "desc", StringComparison.OrdinalIgnoreCase),
            page,
            pageSize,
            cancellationToken);

        return Ok(result);
    }

    /// <summary>
    /// Get appointments for a bounded calendar date range.
    /// </summary>
    [HttpGet("calendar")]
    [ProducesResponseType(typeof(IEnumerable<AppointmentDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> GetCalendarAppointments(
        [FromQuery] DateTime startDate,
        [FromQuery] DateTime endDate,
        [FromQuery] int? doctorId,
        CancellationToken cancellationToken = default)
    {
        var rangeStart = startDate.Date;
        var rangeEnd = endDate.Date;
        var rangeDays = (rangeEnd - rangeStart).Days;
        if (rangeDays < 1 || rangeDays > 42)
        {
            return BadRequest(new
            {
                message = "Calendar date range must be between 1 and 42 days, with an exclusive end date."
            });
        }

        var isStaff = User.IsInRole("Admin") || User.IsInRole("HospitalManager") ||
                      User.IsInRole("Doctor") || User.IsInRole("Nurse") ||
                      User.IsInRole("Receptionist") || User.IsInRole("Pharmacist") ||
                      User.IsInRole("LabTechnician");

        int? patientId = null;
        if (!isStaff)
        {
            var userIdClaim = User.FindFirst(System.Security.Claims.ClaimTypes.NameIdentifier)?.Value
                ?? User.FindFirst("sub")?.Value;
            if (!int.TryParse(userIdClaim, out var userId))
            {
                return Forbid();
            }

            patientId = await _appointmentService.GetPatientIdForUserAsync(
                userId,
                cancellationToken);
            if (!patientId.HasValue)
            {
                return Ok(Array.Empty<AppointmentDto>());
            }
        }

        var appointments = await _appointmentService.GetAppointmentsInRangeAsync(
            rangeStart,
            rangeEnd,
            patientId,
            doctorId,
            cancellationToken);
        return Ok(appointments);
    }

    /// <summary>
    /// Get appointments scoped to the authenticated patient/user (record-level security)
    /// </summary>
    [HttpGet("my-appointments")]
    [ProducesResponseType(typeof(IEnumerable<AppointmentDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    public async Task<IActionResult> GetMyAppointments(CancellationToken cancellationToken = default)
    {
        var userIdClaim = User.FindFirst(System.Security.Claims.ClaimTypes.NameIdentifier)?.Value
            ?? User.FindFirst("sub")?.Value;
        if (string.IsNullOrEmpty(userIdClaim) || !int.TryParse(userIdClaim, out var userId))
        {
            return Unauthorized(new { message = "Authentication token is missing user identifier claim." });
        }

        var appointments = await _appointmentService.GetAppointmentsForUserAsync(userId, cancellationToken);
        return Ok(appointments);
    }

    /// <summary>
    /// Get appointment details by ID
    /// </summary>
    [HttpGet("{id:int}")]
    [ProducesResponseType(typeof(AppointmentDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> GetAppointmentById(int id, CancellationToken cancellationToken = default)
    {
        var appointment = await _appointmentService.GetAppointmentByIdAsync(id, cancellationToken);
        if (appointment is null)
        {
            return NotFound(new { message = $"Appointment with ID '{id}' was not found." });
        }

        var isStaff = User.IsInRole("Admin") || User.IsInRole("HospitalManager") ||
                      User.IsInRole("Doctor") || User.IsInRole("Nurse") ||
                      User.IsInRole("Receptionist") || User.IsInRole("Pharmacist") ||
                      User.IsInRole("LabTechnician");

        if (!isStaff)
        {
            var userIdClaim = User.FindFirst(System.Security.Claims.ClaimTypes.NameIdentifier)?.Value
                ?? User.FindFirst("sub")?.Value;
            if (int.TryParse(userIdClaim, out var userId))
            {
                var resolvedPatientId = await _appointmentService.GetPatientIdForUserAsync(userId, cancellationToken);
                if (!resolvedPatientId.HasValue || appointment.PatientId != resolvedPatientId.Value)
                {
                    return StatusCode(StatusCodes.Status403Forbidden, new { message = "You are not authorized to view another patient's appointment details." });
                }
            }
            else
            {
                return Unauthorized();
            }
        }

        return Ok(appointment);
    }

    /// <summary>
    /// Book a new appointment
    /// </summary>
    [HttpPost]
    [ProducesResponseType(typeof(AppointmentDto), StatusCodes.Status201Created)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> CreateAppointment(
        [FromBody] CreateAppointmentRequest request,
        CancellationToken cancellationToken = default)
    {
        try
        {
            if (User.IsInRole("Patient") || request.PatientId <= 0)
            {
                var userIdClaim = User.FindFirst(System.Security.Claims.ClaimTypes.NameIdentifier)?.Value
                    ?? User.FindFirst("sub")?.Value;
                if (int.TryParse(userIdClaim, out var userId))
                {
                    var resolvedPatientId = await _appointmentService.GetPatientIdForUserAsync(userId, cancellationToken);
                    if (resolvedPatientId.HasValue && resolvedPatientId.Value > 0)
                    {
                        request.PatientId = resolvedPatientId.Value;
                    }
                }
            }

            var created = await _appointmentService.CreateAppointmentAsync(request, cancellationToken);
            _logger.LogInformation("Appointment booked successfully with ID {AppointmentId}", created.AppointmentId);
            return CreatedAtAction(nameof(GetAppointmentById), new { id = created.AppointmentId }, created);
        }
        catch (ValidationException ex)
        {
            var errors = ex.Errors
                .GroupBy(e => e.PropertyName)
                .ToDictionary(g => g.Key, g => g.Select(e => e.ErrorMessage).ToArray());

            return BadRequest(new
            {
                status = 400,
                message = "Validation failed for appointment booking.",
                errors
            });
        }
        catch (InvalidOperationException ex)
        {
            return BadRequest(new { status = 400, message = ex.Message });
        }
    }

    /// <summary>
    /// Update appointment status (e.g., Confirmed, Completed, Cancelled, NoShow)
    /// </summary>
    [HttpPatch("{id:int}/status")]
    [Authorize(Roles = "Admin,HospitalManager,Doctor,Nurse,Receptionist,Patient")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> UpdateAppointmentStatus(
        int id,
        [FromBody] UpdateAppointmentStatusRequest request,
        CancellationToken cancellationToken = default)
    {
        var existing = await _appointmentService.GetAppointmentByIdAsync(id, cancellationToken);
        if (existing is null)
        {
            return NotFound(new { message = $"Appointment with ID '{id}' was not found." });
        }

        var isStaff = User.IsInRole("Admin") || User.IsInRole("HospitalManager") ||
                      User.IsInRole("Doctor") || User.IsInRole("Nurse") ||
                      User.IsInRole("Receptionist");

        if (!isStaff)
        {
            var userIdClaim = User.FindFirst(System.Security.Claims.ClaimTypes.NameIdentifier)?.Value
                ?? User.FindFirst("sub")?.Value;
            if (int.TryParse(userIdClaim, out var userId))
            {
                var resolvedPatientId = await _appointmentService.GetPatientIdForUserAsync(userId, cancellationToken);
                if (!resolvedPatientId.HasValue || existing.PatientId != resolvedPatientId.Value)
                {
                    return StatusCode(StatusCodes.Status403Forbidden, new { message = "You are not authorized to update another patient's appointment." });
                }

                if (request.Status != HospitalManagement.Domain.Enums.AppointmentStatus.Cancelled)
                {
                    return StatusCode(StatusCodes.Status403Forbidden, new { message = "Patients are only authorized to cancel their appointments." });
                }
            }
            else
            {
                return Unauthorized();
            }
        }

        await _appointmentService.UpdateStatusAsync(id, request.Status, request.Notes, cancellationToken);
        _logger.LogInformation("Appointment ID {AppointmentId} status updated to {Status}", id, request.Status);
        return NoContent();
    }

}
