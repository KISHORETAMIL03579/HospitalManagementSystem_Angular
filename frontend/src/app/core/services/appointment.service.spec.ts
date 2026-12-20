import { TestBed } from "@angular/core/testing";
import { provideHttpClient } from "@angular/common/http";
import {
  HttpTestingController,
  provideHttpClientTesting,
} from "@angular/common/http/testing";
import { afterEach, beforeEach, describe, expect, it } from "vitest";
import { AppointmentStatus } from "../models/appointment.models";
import { AppointmentService } from "./appointment.service";

describe("AppointmentService", () => {
  let service: AppointmentService;
  let httpTestingController: HttpTestingController;

  beforeEach(() => {
    TestBed.configureTestingModule({
      providers: [provideHttpClient(), provideHttpClientTesting()],
    });
    service = TestBed.inject(AppointmentService);
    httpTestingController = TestBed.inject(HttpTestingController);
  });

  afterEach(() => {
    httpTestingController.verify();
    TestBed.resetTestingModule();
  });

  it("sends server-side filters, sorting, and paging for appointment search", () => {
    service
      .getAppointmentsPage({
        page: 2,
        pageSize: 10,
        search: "Alice",
        status: AppointmentStatus.Confirmed,
        sortBy: "patientName",
        sortOrder: "asc",
      })
      .subscribe();

    const request = httpTestingController.expectOne(
      (req) => req.url === "/api/v1/appointments/paged",
    );

    expect(request.request.params.get("page")).toBe("2");
    expect(request.request.params.get("pageSize")).toBe("10");
    expect(request.request.params.get("search")).toBe("Alice");
    expect(request.request.params.get("status")).toBe("10");
    expect(request.request.params.get("sortBy")).toBe("patientName");
    expect(request.request.params.get("sortOrder")).toBe("asc");

    request.flush({
      items: [],
      page: 2,
      pageSize: 10,
      totalCount: 0,
      totalPages: 0,
    });
  });

  it("requests only the calendar's visible date range", () => {
    service
      .getCalendarAppointments(
        { startDate: "2026-12-06", endDate: "2026-12-13" },
        7,
      )
      .subscribe();

    const request = httpTestingController.expectOne(
      (req) => req.url === "/api/v1/appointments/calendar",
    );

    expect(request.request.params.get("startDate")).toBe("2026-12-06");
    expect(request.request.params.get("endDate")).toBe("2026-12-13");
    expect(request.request.params.get("doctorId")).toBe("7");
    request.flush([]);
  });
});
