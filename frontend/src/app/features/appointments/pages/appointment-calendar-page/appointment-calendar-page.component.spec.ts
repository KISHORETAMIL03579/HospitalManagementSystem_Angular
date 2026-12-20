import { TestBed } from "@angular/core/testing";
import { ActivatedRoute, convertToParamMap } from "@angular/router";
import { of } from "rxjs";
import { afterEach, describe, expect, it, vi } from "vitest";
import {
  AppointmentCalendarRange,
  AppointmentDto,
} from "@core/models/appointment.models";
import { AppointmentService } from "@core/services/appointment.service";
import { AuthService } from "@core/services/auth.service";
import { DoctorService } from "@core/services/doctor.service";
import { PatientService } from "@core/services/patient.service";
import { SettingsService } from "@core/services/settings.service";
import { AppointmentCalendarPageComponent } from "./appointment-calendar-page.component";

const appointment: AppointmentDto = {
  appointmentId: 77,
  patientId: 4,
  patientName: "Alice Smith",
  medicalRecordNumber: "MRN-004",
  doctorId: 8,
  doctorName: "Taylor Jones",
  specialization: "Cardiology",
  appointmentDate: "2026-12-24",
  timeSlot: "09:00",
  status: 10,
  statusName: "Confirmed",
  reason: "Follow-up",
  createdAt: "2026-12-01",
};

function createFixture(queryParams: Record<string, string> = {}) {
  const appointmentService = {
    getCalendarAppointments: vi.fn((_range: AppointmentCalendarRange) =>
      of([]),
    ),
    getAppointmentById: vi.fn(() => of(appointment)),
    updateAppointmentStatus: vi.fn(() => of(void 0)),
  };

  TestBed.configureTestingModule({
    imports: [AppointmentCalendarPageComponent],
    providers: [
      {
        provide: ActivatedRoute,
        useValue: { queryParamMap: of(convertToParamMap(queryParams)) },
      },
      { provide: AppointmentService, useValue: appointmentService },
      {
        provide: DoctorService,
        useValue: { getDoctors: vi.fn(() => of([])) },
      },
      {
        provide: PatientService,
        useValue: {
          getPatients: vi.fn(() =>
            of({
              items: [],
              totalCount: 0,
              page: 1,
              pageSize: 10,
              totalPages: 0,
            }),
          ),
        },
      },
      {
        provide: AuthService,
        useValue: { isPatient: () => false, isStaff: () => false },
      },
      {
        provide: SettingsService,
        useValue: {
          dateFormat: () => "dd/MM/yyyy",
          timeZone: () => "UTC",
          timeFormat: () => "12",
        },
      },
    ],
  });

  const fixture = TestBed.createComponent(AppointmentCalendarPageComponent);
  fixture.detectChanges();
  return { fixture, appointmentService };
}

describe("AppointmentCalendarPageComponent", () => {
  afterEach(() => {
    TestBed.resetTestingModule();
  });

  it("loads only the visible calendar date range", () => {
    const { fixture, appointmentService } = createFixture();

    expect(appointmentService.getCalendarAppointments).toHaveBeenCalledTimes(1);
    const range = appointmentService.getCalendarAppointments.mock.calls[0][0];
    const rangeLength =
      (Date.parse(range.endDate) - Date.parse(range.startDate)) /
      (24 * 60 * 60 * 1000);
    expect(rangeLength).toBeGreaterThanOrEqual(1);
    expect(rangeLength).toBeLessThanOrEqual(42);
    fixture.destroy();
  });

  it("resolves an appointmentId deep link even when it is outside the visible range", () => {
    const { fixture, appointmentService } = createFixture({
      appointmentId: "77",
    });

    expect(appointmentService.getAppointmentById).toHaveBeenCalledWith(77);
    expect(fixture.componentInstance.selectedAppointment()).toEqual(
      appointment,
    );
    fixture.destroy();
  });
});
