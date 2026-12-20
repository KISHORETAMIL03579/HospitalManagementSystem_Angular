import {
  Component,
  Input,
  Output,
  EventEmitter,
  OnInit,
  OnChanges,
  SimpleChanges,
  inject,
  signal,
  DestroyRef,
} from "@angular/core";
import { takeUntilDestroyed } from "@angular/core/rxjs-interop";
import {
  catchError,
  debounceTime,
  distinctUntilChanged,
  finalize,
  of,
  Subject,
  switchMap,
} from "rxjs";

import { FormsModule } from "@angular/forms";
import { DoctorService } from "@core/services/doctor.service";
import { PatientService } from "@core/services/patient.service";
import { AppointmentService } from "@core/services/appointment.service";
import { AuthService } from "@core/services/auth.service";
import { DoctorDto, TimeSlotDto } from "@core/models/doctor.models";
import { PatientDto, PatientListResponse } from "@core/models/patient.models";
import { IconComponent } from "@shared/components/icon/icon.component";
import { formatCurrency } from "@core/utils/format-utils";

@Component({
  selector: "app-booking-modal",
  standalone: true,
  imports: [FormsModule, IconComponent],
  template: `
    @if (isOpen) {
      <div
        class="fixed inset-0 z-50 bg-slate-900/60 backdrop-blur-xs flex items-center justify-center p-4 animate-in fade-in duration-150"
      >
        <div
          role="dialog"
          aria-modal="true"
          aria-labelledby="booking-modal-title"
          class="bg-white dark:bg-slate-900 rounded-3xl max-w-lg w-full p-6 shadow-2xl border border-slate-200 dark:border-slate-800 space-y-5"
        >
          <!-- Modal Header -->
          <div
            class="flex items-center justify-between border-b border-slate-100 dark:border-slate-800 pb-3"
          >
            <div class="flex items-center gap-3">
              <div
                class="p-2.5 bg-indigo-50 dark:bg-indigo-950/60 text-indigo-600 dark:text-indigo-400 rounded-2xl"
              >
                <app-icon name="calendar" [size]="20"></app-icon>
              </div>
              <div>
                <h3
                  id="booking-modal-title"
                  class="font-bold text-slate-900 dark:text-white text-base"
                >
                  Book Consultation
                </h3>
                <p class="text-xs text-slate-500 dark:text-slate-400">
                  Schedule a clinical consultation with doctor availability
                  checking.
                </p>
              </div>
            </div>
            <button
              type="button"
              (click)="onCloseModal()"
              aria-label="Close modal"
              title="Close modal"
              class="cf-modal-close-btn"
            >
              <app-icon name="x" [size]="20"></app-icon>
            </button>
          </div>
          <!-- Success Message -->
          @if (isSuccess()) {
            <div
              class="p-4 bg-emerald-50 dark:bg-emerald-950/40 border border-emerald-200 dark:border-emerald-800 rounded-2xl flex items-center gap-3 text-emerald-800 dark:text-emerald-300 text-xs font-semibold"
            >
              <app-icon
                name="check-circle"
                [size]="18"
                className="text-emerald-600"
              ></app-icon>
              <span>Appointment booked successfully!</span>
            </div>
          }
          <!-- Error Message -->
          @if (errorMessage()) {
            <div
              class="p-3.5 bg-rose-50 dark:bg-rose-950/40 border border-rose-200 dark:border-rose-800 rounded-2xl text-xs text-rose-700 dark:text-rose-400 flex items-start gap-2"
            >
              <app-icon
                name="alert-circle"
                [size]="16"
                className="text-rose-500 shrink-0 mt-0.5"
              ></app-icon>
              <span>{{ errorMessage() }}</span>
            </div>
          }
          <form (ngSubmit)="handleBook()" class="space-y-4">
            <!-- Patient Selector (Staff only) -->
            @if (isStaff()) {
              <div>
                <label
                  for="booking-patient-search"
                  class="block text-xs font-semibold text-slate-700 dark:text-slate-300 mb-1"
                >
                  Search patients
                </label>
                <input
                  id="booking-patient-search"
                  type="search"
                  [(ngModel)]="patientSearchTerm"
                  (ngModelChange)="onPatientSearchChanged()"
                  name="patientSearchTerm"
                  autocomplete="off"
                  placeholder="Name or MRN"
                  aria-label="Search patients by name or medical record number"
                  class="mb-2 w-full px-3 py-2 text-xs border border-slate-300 dark:border-slate-700 rounded-xl bg-white dark:bg-slate-800 text-slate-900 dark:text-white focus:outline-none focus:ring-2 focus:ring-indigo-500"
                />
                <label
                  for="booking-patient"
                  class="block text-xs font-semibold text-slate-700 dark:text-slate-300 mb-1"
                >
                  Patient
                  <span
                    class="text-rose-500 font-bold ml-0.5"
                    aria-hidden="true"
                    >*</span
                  >
                </label>
                <select
                  id="booking-patient"
                  required
                  [(ngModel)]="patientId"
                  name="patientId"
                  class="w-full px-3 py-2 text-xs border border-slate-300 dark:border-slate-700 rounded-xl bg-white dark:bg-slate-800 text-slate-900 dark:text-white focus:outline-none focus:ring-2 focus:ring-indigo-500 cursor-pointer"
                >
                  <option [ngValue]="0" disabled>Select patient...</option>
                  @for (p of patients(); track p.patientId) {
                    <option [ngValue]="p.patientId">
                      {{ p.fullName }} (MRN: {{ p.medicalRecordNumber }})
                    </option>
                  }
                </select>
                <div
                  class="mt-2 flex items-center justify-between gap-2 text-xs"
                >
                  @if (patientSearchError()) {
                    <span role="alert" class="text-rose-600">{{
                      patientSearchError()
                    }}</span>
                  } @else if (isLoadingPatients()) {
                    <span aria-live="polite" class="text-slate-500"
                      >Searching patients...</span
                    >
                  } @else {
                    <span class="text-slate-500"
                      >Page {{ patientPage() }} of
                      {{ patientTotalPages() || 1 }}</span
                    >
                  }
                  <div class="flex gap-2">
                    <button
                      type="button"
                      (click)="changePatientPage(-1)"
                      [disabled]="isLoadingPatients() || patientPage() <= 1"
                      aria-label="Previous patient page"
                      class="rounded border px-2 py-1 disabled:opacity-50"
                    >
                      Previous
                    </button>
                    <button
                      type="button"
                      (click)="changePatientPage(1)"
                      [disabled]="
                        isLoadingPatients() ||
                        patientPage() >= patientTotalPages()
                      "
                      aria-label="Next patient page"
                      class="rounded border px-2 py-1 disabled:opacity-50"
                    >
                      Next
                    </button>
                  </div>
                </div>
              </div>
            }
            <!-- Doctor Selector -->
            <div>
              <label
                for="booking-doctor"
                class="block text-xs font-semibold text-slate-700 dark:text-slate-300 mb-1"
              >
                Consulting Doctor
                <span class="text-rose-500 font-bold ml-0.5" aria-hidden="true"
                  >*</span
                >
              </label>
              <select
                id="booking-doctor"
                required
                [(ngModel)]="doctorId"
                (ngModelChange)="onDoctorOrDateChange()"
                name="doctorId"
                class="w-full px-3 py-2 text-xs border border-slate-300 dark:border-slate-700 rounded-xl bg-white dark:bg-slate-800 text-slate-900 dark:text-white focus:outline-none focus:ring-2 focus:ring-indigo-500 cursor-pointer"
              >
                <option [ngValue]="0" disabled>Select doctor...</option>
                @for (d of doctors(); track d) {
                  <option [ngValue]="d.doctorId">
                    Dr. {{ d.fullName }} — {{ d.specialization }} ({{
                      formatFee(d.consultationFee)
                    }})
                  </option>
                }
              </select>
            </div>
            <!-- Date & Time Row -->
            <div class="grid grid-cols-1 sm:grid-cols-2 gap-3">
              <div>
                <label
                  for="booking-date"
                  class="block text-xs font-semibold text-slate-700 dark:text-slate-300 mb-1"
                >
                  Appointment Date
                  <span
                    class="text-rose-500 font-bold ml-0.5"
                    aria-hidden="true"
                    >*</span
                  >
                </label>
                <input
                  id="booking-date"
                  type="date"
                  required
                  [min]="minDate"
                  [(ngModel)]="appointmentDate"
                  (ngModelChange)="onDoctorOrDateChange()"
                  name="appointmentDate"
                  class="w-full px-3 py-2 text-xs border border-slate-300 dark:border-slate-700 rounded-xl bg-white dark:bg-slate-800 text-slate-900 dark:text-white focus:outline-none focus:ring-2 focus:ring-indigo-500"
                />
              </div>
              <div>
                <label
                  for="booking-time-slot"
                  class="block text-xs font-semibold text-slate-700 dark:text-slate-300 mb-1"
                >
                  Time Slot
                  <span
                    class="text-rose-500 font-bold ml-0.5"
                    aria-hidden="true"
                    >*</span
                  >
                </label>
                @if (isLoadingSlots()) {
                  <div class="text-xs text-slate-400 py-2">
                    Checking availability...
                  </div>
                }
                @if (!isLoadingSlots()) {
                  <select
                    id="booking-time-slot"
                    required
                    [(ngModel)]="timeSlot"
                    name="timeSlot"
                    class="w-full px-3 py-2 text-xs border border-slate-300 dark:border-slate-700 rounded-xl bg-white dark:bg-slate-800 text-slate-900 dark:text-white focus:outline-none focus:ring-2 focus:ring-indigo-500 cursor-pointer"
                  >
                    @if (availableSlots().length === 0) {
                      <option value="09:00">09:00 AM (Default)</option>
                    }
                    @for (s of availableSlots(); track s) {
                      <option
                        [value]="s.startTime.substring(0, 5)"
                        [disabled]="!s.isBookable"
                      >
                        {{ s.startTime.substring(0, 5) }} -
                        {{ s.endTime.substring(0, 5) }}
                        {{ !s.isBookable ? "(Unavailable)" : "" }}
                      </option>
                    }
                  </select>
                }
              </div>
            </div>
            <!-- Reason Field -->
            <div>
              <label
                for="booking-reason"
                class="block text-xs font-semibold text-slate-700 dark:text-slate-300 mb-1"
              >
                Reason for Consultation
              </label>
              <input
                id="booking-reason"
                type="text"
                placeholder="e.g. Regular Follow-up, Chest Discomfort, Lab Report Review"
                [(ngModel)]="reason"
                name="reason"
                class="w-full px-3 py-2 text-xs border border-slate-300 dark:border-slate-700 rounded-xl bg-white dark:bg-slate-800 text-slate-900 dark:text-white focus:outline-none focus:ring-2 focus:ring-indigo-500"
              />
            </div>
            <!-- Notes Field -->
            <div>
              <label
                for="booking-notes"
                class="block text-xs font-semibold text-slate-700 dark:text-slate-300 mb-1"
              >
                Clinical Notes / Symptoms
              </label>
              <textarea
                id="booking-notes"
                rows="2"
                placeholder="Additional notes for the specialist..."
                [(ngModel)]="notes"
                name="notes"
                class="w-full px-3 py-2 text-xs border border-slate-300 dark:border-slate-700 rounded-xl bg-white dark:bg-slate-800 text-slate-900 dark:text-white focus:outline-none focus:ring-2 focus:ring-indigo-500"
              ></textarea>
            </div>
            <!-- Modal Actions -->
            <div
              class="flex items-center justify-end gap-2 pt-2 border-t border-slate-100 dark:border-slate-800"
            >
              <button
                type="button"
                (click)="onCloseModal()"
                class="cf-btn-cancel"
              >
                Cancel
              </button>
              <button
                type="submit"
                [disabled]="
                  isBooking() ||
                  (isStaff() && patientId === 0) ||
                  doctorId === 0
                "
                class="px-5 py-2 text-xs font-semibold bg-indigo-600 hover:bg-indigo-700 text-white rounded-xl shadow-sm transition-colors flex items-center gap-1.5 disabled:opacity-50 cursor-pointer"
              >
                <app-icon name="calendar" [size]="14"></app-icon>
                <span>{{
                  isBooking() ? "Booking..." : "Confirm Appointment"
                }}</span>
              </button>
            </div>
          </form>
        </div>
      </div>
    }
  `,
})
export class BookingModalComponent implements OnInit, OnChanges {
  private doctorService = inject(DoctorService);
  private patientService = inject(PatientService);
  private appointmentService = inject(AppointmentService);
  private authService = inject(AuthService);
  private destroyRef = inject(DestroyRef);
  private readonly patientSearch$ = new Subject<{
    search: string;
    page: number;
  }>();

  @Input() isOpen = false;
  @Input() preselectedPatientId?: number;
  @Input() preselectedDoctorId?: number;
  @Input() preselectedDate?: string;
  @Input() preselectedTimeSlot?: string;

  @Output() close = new EventEmitter<void>();
  @Output() appointmentBooked = new EventEmitter<void>();

  readonly isStaff = this.authService.isStaff;
  readonly minDate = new Date().toISOString().split("T")[0];

  patientId = 0;
  doctorId = 0;
  appointmentDate = new Date().toISOString().split("T")[0];
  timeSlot = "09:00";
  reason = "";
  notes = "";
  patientSearchTerm = "";
  private readonly patientPageSize = 10;

  readonly doctors = signal<DoctorDto[]>([]);
  readonly patients = signal<PatientDto[]>([]);
  readonly patientPage = signal(1);
  readonly patientTotalPages = signal(0);
  readonly isLoadingPatients = signal(false);
  readonly patientSearchError = signal<string | null>(null);
  readonly availableSlots = signal<TimeSlotDto[]>([]);
  readonly isLoadingSlots = signal(false);
  readonly isBooking = signal(false);
  readonly isSuccess = signal(false);
  readonly errorMessage = signal<string | null>(null);

  ngOnInit(): void {
    this.doctorService.getDoctors().subscribe((docs) => this.doctors.set(docs));
    if (this.isStaff()) {
      this.patientSearch$
        .pipe(
          debounceTime(250),
          distinctUntilChanged(
            (previous, current) =>
              previous.search === current.search &&
              previous.page === current.page,
          ),
          switchMap(({ search, page }) => {
            this.isLoadingPatients.set(true);
            this.patientSearchError.set(null);
            return this.patientService
              .getPatients(search, page, this.patientPageSize)
              .pipe(
                catchError(() => {
                  this.patientSearchError.set(
                    "Unable to search patients. Please try again.",
                  );
                  return of(null);
                }),
                finalize(() => this.isLoadingPatients.set(false)),
              );
          }),
          takeUntilDestroyed(this.destroyRef),
        )
        .subscribe((response: PatientListResponse | null) => {
          if (!response) return;
          this.patients.set(response.items);
          this.patientPage.set(response.page);
          this.patientTotalPages.set(response.totalPages);
        });
      this.patientSearch$.next({ search: "", page: 1 });
    }
  }

  ngOnChanges(changes: SimpleChanges): void {
    if (changes["preselectedPatientId"]) {
      this.patientId = this.preselectedPatientId ?? 0;
    }
    if (changes["preselectedDoctorId"]) {
      this.doctorId = this.preselectedDoctorId ?? 0;
    }
    if (changes["preselectedDate"]) {
      this.appointmentDate =
        this.preselectedDate ?? new Date().toISOString().split("T")[0];
    }
    if (changes["preselectedTimeSlot"]) {
      this.timeSlot = this.preselectedTimeSlot?.substring(0, 5) ?? "09:00";
    }
    if (changes["isOpen"]) {
      if (this.isOpen) {
        this.patientId = this.preselectedPatientId ?? 0;
        this.doctorId = this.preselectedDoctorId ?? 0;
        this.appointmentDate =
          this.preselectedDate ?? new Date().toISOString().split("T")[0];
        this.timeSlot = this.preselectedTimeSlot?.substring(0, 5) ?? "09:00";
        this.reason = "";
        this.notes = "";
        this.errorMessage.set(null);
        this.isSuccess.set(false);
        if (this.doctorId > 0) this.fetchAvailability();
      } else {
        this.resetForm();
      }
    }
  }

  onPatientSearchChanged(): void {
    this.patientPage.set(1);
    this.patientSearch$.next({
      search: this.patientSearchTerm.trim(),
      page: 1,
    });
  }

  changePatientPage(offset: number): void {
    const nextPage = this.patientPage() + offset;
    if (nextPage < 1 || nextPage > this.patientTotalPages()) return;
    this.patientPage.set(nextPage);
    this.patientSearch$.next({
      search: this.patientSearchTerm.trim(),
      page: nextPage,
    });
  }

  private resetForm(): void {
    this.patientId = 0;
    this.doctorId = 0;
    this.appointmentDate = new Date().toISOString().split("T")[0];
    this.timeSlot = "09:00";
    this.reason = "";
    this.notes = "";
    this.availableSlots.set([]);
    this.errorMessage.set(null);
    this.isSuccess.set(false);
  }

  onDoctorOrDateChange(): void {
    if (this.doctorId > 0 && this.appointmentDate) {
      this.fetchAvailability();
    }
  }

  fetchAvailability(): void {
    this.isLoadingSlots.set(true);
    this.doctorService
      .getDoctorAvailability(this.doctorId, this.appointmentDate)
      .subscribe({
        next: (avail) => {
          this.availableSlots.set(avail.slots || []);
          this.isLoadingSlots.set(false);
          const bookable = (avail.slots || []).find((s) => s.isBookable);
          if (bookable) {
            this.timeSlot = bookable.startTime.substring(0, 5);
          }
        },
        error: () => this.isLoadingSlots.set(false),
      });
  }

  formatFee(fee?: number): string {
    return formatCurrency(fee || 0);
  }

  handleBook(): void {
    this.errorMessage.set(null);
    this.isBooking.set(true);

    const fullSlot =
      this.timeSlot.length === 5 ? `${this.timeSlot}:00` : this.timeSlot;

    this.appointmentService
      .createAppointment({
        patientId: this.isStaff() ? this.patientId : undefined,
        doctorId: this.doctorId,
        appointmentDate: this.appointmentDate,
        timeSlot: fullSlot,
        reason: this.reason || "General Consultation",
        notes: this.notes,
      })
      .subscribe({
        next: () => {
          this.isBooking.set(false);
          this.isSuccess.set(true);
          this.appointmentBooked.emit();
          setTimeout(() => {
            this.isSuccess.set(false);
            this.close.emit();
          }, 1200);
        },
        error: (err) => {
          this.isBooking.set(false);
          this.errorMessage.set(
            err?.error?.message ||
              "Failed to book appointment. Please select another slot or doctor.",
          );
        },
      });
  }

  onCloseModal(): void {
    this.close.emit();
  }
}
