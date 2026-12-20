import { TestBed } from "@angular/core/testing";
import { By } from "@angular/platform-browser";
import { ActivatedRoute, Router } from "@angular/router";
import { Observable, of, throwError } from "rxjs";
import { afterEach, describe, expect, it, vi } from "vitest";
import {
  AppointmentDto,
  AppointmentStatus,
  PagedAppointmentsResponse,
} from "@core/models/appointment.models";
import { AppointmentService } from "@core/services/appointment.service";
import { AuthService } from "@core/services/auth.service";
import { ConfirmDialogService } from "@shared/services/confirm-dialog.service";
import { DoctorService } from "@core/services/doctor.service";
import { PatientService } from "@core/services/patient.service";
import { SettingsService } from "@core/services/settings.service";
import { AppointmentListPageComponent } from "./appointment-list-page.component";

function createFixture(
  appointmentsPageRequest: Observable<PagedAppointmentsResponse> = of({
    items: [],
    page: 1,
    pageSize: 10,
    totalCount: 0,
    totalPages: 0,
  }),
  view = "table",
  extraQueryParams: Record<string, string> = {},
) {
  const appointmentService = {
    getAppointments: vi.fn(() => of([])),
    getAppointmentsPage: vi.fn(() => appointmentsPageRequest),
    updateAppointmentStatus: vi.fn(() => of(void 0)),
  };

  TestBed.configureTestingModule({
    imports: [AppointmentListPageComponent],
    providers: [
      {
        provide: ActivatedRoute,
        useValue: { queryParams: of({ view, ...extraQueryParams }) },
      },
      {
        provide: Router,
        useValue: { navigate: vi.fn().mockResolvedValue(true) },
      },
      { provide: AppointmentService, useValue: appointmentService },
      {
        provide: DoctorService,
        useValue: {
          getDoctors: vi.fn(() => of([])),
          getDoctorAvailability: vi.fn(() => of({ slots: [] })),
        },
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
          settings: () => ({
            dateFormat: "dd/MM/yyyy",
            timeZone: "Asia/Kolkata",
            timeFormat: "12",
          }),
        },
      },
      { provide: ConfirmDialogService, useValue: { confirm: vi.fn() } },
    ],
  });

  const fixture = TestBed.createComponent(AppointmentListPageComponent);
  fixture.detectChanges();
  return {
    fixture,
    appointmentService,
    router: TestBed.inject(Router),
  };
}

afterEach(() => {
  TestBed.resetTestingModule();
});

describe("AppointmentListPageComponent", () => {
  it("keeps the appointments page table-focused and retains booking action", () => {
    const { fixture } = createFixture();
    const buttonLabels = fixture.debugElement
      .queryAll(By.css("button"))
      .map((button) => button.nativeElement.textContent.trim());

    expect(buttonLabels).toContain("Book Appointment");
    expect(buttonLabels).not.toContain("Calendar");
  });

  it("redirects legacy calendar query links and preserves appointmentId", () => {
    const { router, appointmentService } = createFixture(
      undefined,
      "calendar",
      {
        appointmentId: "12",
      },
    );

    expect(router.navigate).toHaveBeenCalledWith(["/calendar"], {
      queryParams: { appointmentId: "12" },
      replaceUrl: true,
    });
    expect(appointmentService.getAppointmentsPage).not.toHaveBeenCalled();
  });

  it("debounces repeated table search and status changes", async () => {
    const { fixture, appointmentService } = createFixture(undefined, "table");
    const page = fixture.componentInstance;
    const initialRequestCount =
      appointmentService.getAppointmentsPage.mock.calls.length;

    vi.useFakeTimers();
    try {
      page.onLocalFilterChange();
      page.onLocalFilterChange();
      page.onLocalFilterChange();

      expect(appointmentService.getAppointmentsPage).toHaveBeenCalledTimes(
        initialRequestCount,
      );
      await vi.advanceTimersByTimeAsync(251);
      expect(appointmentService.getAppointmentsPage).toHaveBeenCalledTimes(
        initialRequestCount + 1,
      );
    } finally {
      vi.useRealTimers();
    }
  });

  it("keeps server-filtered numeric appointment statuses visible in the table", () => {
    const appointment: AppointmentDto = {
      appointmentId: 12,
      patientId: 4,
      patientName: "Alice Smith",
      medicalRecordNumber: "MRN-004",
      doctorId: 8,
      doctorName: "Taylor Jones",
      specialization: "Cardiology",
      appointmentDate: "2026-12-24",
      timeSlot: "09:00",
      status: AppointmentStatus.Confirmed,
      statusName: "Confirmed",
      reason: "Follow-up",
      createdAt: "2026-12-01",
    };
    const { fixture } = createFixture(
      of({
        items: [appointment],
        page: 1,
        pageSize: 10,
        totalCount: 1,
        totalPages: 1,
      }),
      "table",
    );
    const page = fixture.componentInstance;
    page.selectedStatusFilter = "Confirmed";

    expect(page.allAppointments()).toEqual([appointment]);
  });

  it("exposes a retryable error instead of presenting a failed request as empty", () => {
    const { fixture } = createFixture(
      throwError(() => new Error("network unavailable")),
      "table",
    );
    const page = fixture.componentInstance;

    expect(page.appointmentsError()).toBe(
      "Unable to load appointments. Please retry.",
    );
    expect(fixture.nativeElement.textContent).toContain("Retry");
    expect(fixture.nativeElement.textContent).not.toContain(
      "No appointment records match your filters.",
    );
  });
});
