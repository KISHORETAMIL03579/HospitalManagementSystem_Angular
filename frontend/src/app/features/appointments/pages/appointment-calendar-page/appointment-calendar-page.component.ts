import {
  Component,
  DestroyRef,
  HostListener,
  OnInit,
  inject,
  signal,
} from "@angular/core";

import { FormsModule } from "@angular/forms";
import { ActivatedRoute, RouterModule } from "@angular/router";
import { takeUntilDestroyed } from "@angular/core/rxjs-interop";
import { AppointmentService } from "@core/services/appointment.service";
import { DoctorService } from "@core/services/doctor.service";
import { AuthService } from "@core/services/auth.service";
import {
  AppointmentCalendarRange,
  AppointmentDto,
  AppointmentStatus,
} from "@core/models/appointment.models";
import { DoctorDto } from "@core/models/doctor.models";
import { IconComponent } from "@shared/components/icon/icon.component";
import { BookingModalComponent } from "@features/appointments/components/booking-modal/booking-modal.component";
import { AppointmentDetailsComponent } from "@features/appointments/components/appointment-details/appointment-details.component";
import { AppointmentCalendarViewComponent } from "@features/appointments/components/appointment-calendar-view/appointment-calendar-view.component";

@Component({
  selector: "app-appointment-calendar-page",
  standalone: true,
  imports: [
    FormsModule,
    RouterModule,
    IconComponent,
    BookingModalComponent,
    AppointmentDetailsComponent,
    AppointmentCalendarViewComponent,
  ],
  template: `
    <div class="space-y-4">
      @if (appointmentsError()) {
        <div
          role="alert"
          class="rounded-xl border border-rose-200 bg-rose-50 p-4 text-sm text-rose-800 dark:border-rose-800 dark:bg-rose-950/40 dark:text-rose-300"
        >
          <div class="flex items-center justify-between gap-3">
            <span>{{ appointmentsError() }}</span>
            <button
              type="button"
              (click)="loadAppointments()"
              class="font-semibold underline"
            >
              Retry
            </button>
          </div>
        </div>
      }

      <!-- Calendar View (Pixel-aligned with User Design Screenshots) -->
      <app-appointment-calendar-view
        [appointments]="appointments()"
        [doctors]="doctors()"
        (visibleDateRangeChange)="onVisibleDateRangeChange($event)"
        (selectAppointment)="openDossier($event)"
        (bookAppointment)="handleBookRequest($event)"
      ></app-appointment-calendar-view>

      <!-- ======================================================== -->
      <!-- Appointment Dossier Modal (Matches Recommended Header)   -->
      <!-- ======================================================== -->
      @if (selectedAppointment()) {
        <div
          class="fixed inset-0 z-50 bg-slate-950/60 backdrop-blur-xs flex items-center justify-center p-4 animate-fade-in"
        >
          <div
            role="dialog"
            aria-modal="true"
            aria-labelledby="appointment-dossier-title"
            class="bg-white dark:bg-[#141519] w-full max-w-xl rounded-3xl border border-slate-200 dark:border-slate-800 shadow-2xl p-6 sm:p-7 space-y-5"
          >
            <!-- 1. Header with Back Button and Close Icon -->
            <div
              class="flex items-center justify-between pb-4 border-b border-slate-100 dark:border-slate-800"
            >
              <div class="flex items-center gap-3">
                <button
                  type="button"
                  (click)="onBackFromDossier()"
                  class="flex items-center gap-1.5 px-3 py-1.5 rounded-full border border-slate-200 dark:border-slate-700 bg-slate-100 dark:bg-[#1b1c21] text-xs font-semibold text-slate-700 dark:text-slate-200 hover:bg-slate-200 dark:hover:bg-slate-700 transition cursor-pointer shadow-2xs"
                >
                  <app-icon name="arrow-left" [size]="14"></app-icon>
                  <span>Back</span>
                </button>
                <div>
                  <h3
                    id="appointment-dossier-title"
                    class="text-base sm:text-lg font-bold text-slate-900 dark:text-white"
                  >
                    Appointment Dossier
                  </h3>
                  <p class="text-xs text-slate-500 dark:text-slate-400">
                    Appointment details and clinical information
                  </p>
                </div>
              </div>
              <!-- Single Close Icon (No redundant bottom close button) -->
              <button
                type="button"
                (click)="closeDossier()"
                class="p-1.5 rounded-full text-slate-400 hover:text-slate-700 dark:hover:text-white hover:bg-slate-100 dark:hover:bg-slate-800 transition cursor-pointer"
              >
                <app-icon name="x" [size]="18"></app-icon>
              </button>
            </div>
            <app-appointment-details
              [appointment]="selectedAppointment()!"
            ></app-appointment-details>

            <div
              class="flex flex-wrap items-center justify-between gap-3 pt-4 border-t border-slate-100 dark:border-slate-800"
            >
              <div class="flex items-center gap-2">
                <button
                  type="button"
                  (click)="onEditAppointment(selectedAppointment()!)"
                  class="flex items-center gap-1.5 px-4 py-2 rounded-full border border-slate-300 dark:border-slate-700 hover:bg-slate-100 dark:hover:bg-slate-800 text-xs font-semibold text-slate-700 dark:text-slate-200 transition cursor-pointer shadow-2xs"
                >
                  <app-icon name="edit" [size]="14"></app-icon>
                  <span>Edit appointment</span>
                </button>
                <button
                  type="button"
                  (click)="toggleStatusDropdown()"
                  class="flex items-center gap-1.5 px-4 py-2 rounded-full bg-slate-900 hover:bg-slate-800 dark:bg-white dark:hover:bg-slate-100 text-white dark:text-slate-900 text-xs font-semibold transition cursor-pointer shadow-xs"
                >
                  <app-icon name="check-circle" [size]="14"></app-icon>
                  <span>Update status</span>
                </button>
              </div>
              <!-- Quick Status Change Pills (when Update status is clicked) -->
              @if (showStatusMenu()) {
                <div
                  class="flex flex-wrap items-center gap-1.5 animate-fade-in"
                >
                  <button
                    type="button"
                    (click)="onUpdateStatus(AppointmentStatus.Confirmed)"
                    class="px-2.5 py-1 rounded-full text-xs font-semibold bg-blue-50 text-blue-700 border border-blue-200 hover:bg-blue-100 transition cursor-pointer"
                  >
                    Confirm
                  </button>
                  <button
                    type="button"
                    (click)="onUpdateStatus(AppointmentStatus.CheckedIn)"
                    class="px-2.5 py-1 rounded-full text-xs font-semibold bg-amber-50 text-amber-700 border border-amber-200 hover:bg-amber-100 transition cursor-pointer"
                  >
                    Check In
                  </button>
                  <button
                    type="button"
                    (click)="onUpdateStatus(AppointmentStatus.Completed)"
                    class="px-2.5 py-1 rounded-full text-xs font-semibold bg-emerald-50 text-emerald-700 border border-emerald-200 hover:bg-emerald-100 transition cursor-pointer"
                  >
                    Complete
                  </button>
                  <button
                    type="button"
                    (click)="onUpdateStatus(AppointmentStatus.Cancelled)"
                    class="px-2.5 py-1 rounded-full text-xs font-semibold bg-rose-50 text-rose-700 border border-rose-200 hover:bg-rose-100 transition cursor-pointer"
                  >
                    Cancel
                  </button>
                </div>
              }
            </div>
          </div>
        </div>
      }

      <!-- Booking Modal -->
      <app-booking-modal
        [isOpen]="isBookingModalOpen()"
        [preselectedDoctorId]="preselectedDoctorId"
        [preselectedDate]="preselectedDate"
        (close)="onBookingModalClose()"
        (appointmentBooked)="loadAppointments()"
      ></app-booking-modal>
    </div>
  `,
})
export class AppointmentCalendarPageComponent implements OnInit {
  private appointmentService = inject(AppointmentService);
  private doctorService = inject(DoctorService);
  private authService = inject(AuthService);
  private route = inject(ActivatedRoute);
  private destroyRef = inject(DestroyRef);
  private currentDateRange: AppointmentCalendarRange | null = null;
  private hasLoadedCalendarRange = false;
  private requestedAppointmentId: number | null = null;
  private appointmentLookupInProgressId: number | null = null;

  readonly AppointmentStatus = AppointmentStatus;

  readonly isPatient = this.authService.isPatient;
  readonly appointments = signal<AppointmentDto[]>([]);
  readonly appointmentsError = signal<string | null>(null);
  readonly doctors = signal<DoctorDto[]>([]);
  readonly isLoading = signal(false);

  readonly isBookingModalOpen = signal(false);
  readonly selectedAppointment = signal<AppointmentDto | null>(null);
  readonly showStatusMenu = signal(false);

  preselectedDoctorId?: number;
  preselectedDate?: string;

  ngOnInit(): void {
    this.route.queryParamMap
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe((params) => {
        const appointmentId = Number(params.get("appointmentId"));
        this.requestedAppointmentId =
          Number.isSafeInteger(appointmentId) && appointmentId > 0
            ? appointmentId
            : null;
        this.selectRequestedAppointment(this.appointments());
      });

    this.doctorService.getDoctors().subscribe({
      next: (docs) => this.doctors.set(docs || []),
      error: (err) => console.error("Failed to load doctors:", err),
    });
  }

  onVisibleDateRangeChange(range: AppointmentCalendarRange): void {
    if (
      this.currentDateRange &&
      this.currentDateRange.startDate === range.startDate &&
      this.currentDateRange.endDate === range.endDate
    ) {
      return;
    }

    this.currentDateRange = range;
    this.loadAppointments(range);
  }

  loadAppointments(range = this.currentDateRange): void {
    if (!range) return;

    this.currentDateRange = range;
    this.isLoading.set(true);
    this.appointmentsError.set(null);
    this.appointmentService.getCalendarAppointments(range).subscribe({
      next: (data) => {
        this.appointments.set(data);
        this.hasLoadedCalendarRange = true;
        this.selectRequestedAppointment(data);
        this.isLoading.set(false);
      },
      error: (err) => {
        console.error("Failed to load appointments:", err);
        this.appointmentsError.set(
          "Unable to load appointments for this calendar range. Please retry.",
        );
        this.isLoading.set(false);
      },
    });
  }

  private selectRequestedAppointment(appointments: AppointmentDto[]): void {
    const appointmentId = this.requestedAppointmentId;
    if (!appointmentId || !this.hasLoadedCalendarRange) return;

    const appointment = appointments.find(
      (item) => item.appointmentId === appointmentId,
    );
    if (appointment) {
      this.openDossier(appointment);
      this.requestedAppointmentId = null;
      return;
    }

    if (this.appointmentLookupInProgressId === appointmentId) return;
    this.appointmentLookupInProgressId = appointmentId;
    this.appointmentService.getAppointmentById(appointmentId).subscribe({
      next: (appointmentDetails) => {
        this.appointmentLookupInProgressId = null;
        if (this.requestedAppointmentId === appointmentId) {
          this.openDossier(appointmentDetails);
          this.requestedAppointmentId = null;
        }
      },
      error: (err) => {
        this.appointmentLookupInProgressId = null;
        if (this.requestedAppointmentId === appointmentId) {
          this.requestedAppointmentId = null;
          console.error("Failed to load requested appointment:", err);
        }
      },
    });
  }

  openDossier(apt: AppointmentDto): void {
    this.showStatusMenu.set(false);
    this.selectedAppointment.set(apt);
  }

  onBackFromDossier(): void {
    this.showStatusMenu.set(false);
    this.selectedAppointment.set(null);
  }

  closeDossier(): void {
    this.showStatusMenu.set(false);
    this.selectedAppointment.set(null);
  }

  @HostListener("document:keydown.escape")
  closeDossierOnEscape(): void {
    if (this.selectedAppointment()) {
      this.closeDossier();
    }
  }

  onEditAppointment(apt: AppointmentDto): void {
    this.closeDossier();
    this.preselectedDoctorId = apt.doctorId;
    this.preselectedDate = apt.appointmentDate
      ? apt.appointmentDate.slice(0, 10)
      : undefined;
    this.isBookingModalOpen.set(true);
  }

  toggleStatusDropdown(): void {
    this.showStatusMenu.update((v) => !v);
  }

  onUpdateStatus(status: AppointmentStatus): void {
    const apt = this.selectedAppointment();
    if (!apt) return;

    this.appointmentService
      .updateAppointmentStatus(apt.appointmentId, status)
      .subscribe({
        next: () => {
          this.loadAppointments();
          this.selectedAppointment.update((current) =>
            current ? { ...current, status } : null,
          );
          this.showStatusMenu.set(false);
        },
        error: (err) => console.error("Failed to update status:", err),
      });
  }

  openNewBooking(): void {
    this.preselectedDoctorId = undefined;
    this.preselectedDate = undefined;
    this.isBookingModalOpen.set(true);
  }

  handleBookRequest(req: { date?: string; doctorId?: number }): void {
    this.preselectedDate = req.date;
    this.preselectedDoctorId = req.doctorId;
    this.isBookingModalOpen.set(true);
  }

  onBookingModalClose(): void {
    this.isBookingModalOpen.set(false);
    this.preselectedDoctorId = undefined;
    this.preselectedDate = undefined;
  }
}
