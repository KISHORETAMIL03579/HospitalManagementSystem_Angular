import { SimpleChange } from "@angular/core";
import { TestBed } from "@angular/core/testing";
import { of } from "rxjs";
import { afterEach, describe, expect, it, vi } from "vitest";
import { AppointmentService } from "@core/services/appointment.service";
import { AuthService } from "@core/services/auth.service";
import { DoctorService } from "@core/services/doctor.service";
import { PatientService } from "@core/services/patient.service";
import { BookingModalComponent } from "./booking-modal.component";

describe("BookingModalComponent", () => {
  afterEach(() => {
    vi.useRealTimers();
    TestBed.resetTestingModule();
  });

  it("applies preselection and clears stale values when the modal closes", () => {
    TestBed.configureTestingModule({
      imports: [BookingModalComponent],
      providers: [
        {
          provide: DoctorService,
          useValue: {
            getDoctors: vi.fn(() => of([])),
            getDoctorAvailability: vi.fn(() => of({ slots: [] })),
          },
        },
        { provide: PatientService, useValue: { getPatients: vi.fn() } },
        {
          provide: AppointmentService,
          useValue: { createAppointment: vi.fn() },
        },
        { provide: AuthService, useValue: { isStaff: () => false } },
      ],
    });

    const fixture = TestBed.createComponent(BookingModalComponent);
    const component = fixture.componentInstance;
    fixture.detectChanges();

    component.preselectedDoctorId = 42;
    component.preselectedDate = "2026-12-24";
    component.isOpen = true;
    component.ngOnChanges({
      preselectedDoctorId: new SimpleChange(undefined, 42, true),
      preselectedDate: new SimpleChange(undefined, "2026-12-24", true),
      isOpen: new SimpleChange(false, true, true),
    });

    expect(component.doctorId).toBe(42);
    expect(component.appointmentDate).toBe("2026-12-24");

    component.isOpen = false;
    component.ngOnChanges({
      isOpen: new SimpleChange(true, false, false),
    });

    expect(component.doctorId).toBe(0);
    expect(component.availableSlots()).toEqual([]);
    expect(component.reason).toBe("");
  });

  it("searches patients in bounded pages and requests the next page", async () => {
    vi.useFakeTimers();
    const getPatients = vi.fn(() =>
      of({
        items: [],
        totalCount: 25,
        page: 1,
        pageSize: 10,
        totalPages: 3,
      }),
    );
    TestBed.configureTestingModule({
      imports: [BookingModalComponent],
      providers: [
        {
          provide: DoctorService,
          useValue: { getDoctors: vi.fn(() => of([])) },
        },
        { provide: PatientService, useValue: { getPatients } },
        { provide: AppointmentService, useValue: {} },
        { provide: AuthService, useValue: { isStaff: () => true } },
      ],
    });

    const fixture = TestBed.createComponent(BookingModalComponent);
    fixture.detectChanges();
    await vi.advanceTimersByTimeAsync(251);
    expect(getPatients).toHaveBeenLastCalledWith("", 1, 10);

    const component = fixture.componentInstance;
    component.patientSearchTerm = "MRN-";
    component.onPatientSearchChanged();
    await vi.advanceTimersByTimeAsync(251);
    component.changePatientPage(1);
    await vi.advanceTimersByTimeAsync(251);

    expect(getPatients).toHaveBeenLastCalledWith("MRN-", 2, 10);
  });
});
