import { TestBed } from "@angular/core/testing";
import { DateTime } from "luxon";
import { afterEach, describe, expect, it, vi } from "vitest";
import { SettingsService } from "@core/services/settings.service";
import { AppointmentCalendarViewComponent } from "./appointment-calendar-view.component";

describe("AppointmentCalendarViewComponent", () => {
  afterEach(() => {
    TestBed.resetTestingModule();
  });

  it("emits the displayed month-grid range as an exclusive-end interval", () => {
    TestBed.configureTestingModule({
      imports: [AppointmentCalendarViewComponent],
      providers: [
        {
          provide: SettingsService,
          useValue: { timeZone: () => "UTC" },
        },
      ],
    });

    const fixture = TestBed.createComponent(AppointmentCalendarViewComponent);
    const component = fixture.componentInstance;
    const rangeChange = vi.fn();
    component.visibleDateRangeChange.subscribe(rangeChange);
    component.activeDate.set(DateTime.fromISO("2026-05-15"));
    fixture.detectChanges();

    expect(component.visibleDateRange()).toEqual({
      startDate: "2026-04-26",
      endDate: "2026-06-07",
    });
    expect(rangeChange).toHaveBeenLastCalledWith({
      startDate: "2026-04-26",
      endDate: "2026-06-07",
    });
    fixture.destroy();
  });

  it("uses seven-day and one-day ranges for week and day views", () => {
    TestBed.configureTestingModule({
      imports: [AppointmentCalendarViewComponent],
      providers: [
        {
          provide: SettingsService,
          useValue: { timeZone: () => "UTC" },
        },
      ],
    });

    const fixture = TestBed.createComponent(AppointmentCalendarViewComponent);
    const component = fixture.componentInstance;
    component.activeDate.set(DateTime.fromISO("2026-12-09"));
    component.granularity.set("week");
    fixture.detectChanges();

    expect(component.visibleDateRange()).toEqual({
      startDate: "2026-12-06",
      endDate: "2026-12-13",
    });

    component.granularity.set("day");
    fixture.detectChanges();
    expect(component.visibleDateRange()).toEqual({
      startDate: "2026-12-09",
      endDate: "2026-12-10",
    });
    fixture.destroy();
  });
});
