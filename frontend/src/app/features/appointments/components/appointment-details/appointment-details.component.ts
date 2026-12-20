import { Component, inject, input } from "@angular/core";
import { AppointmentDto } from "@core/models/appointment.models";
import { SettingsService } from "@core/services/settings.service";
import { formatDateByPattern, formatTimeSlot } from "@core/utils/date-utils";
import { StatusBadgeComponent } from "@shared/components/status-badge/status-badge.component";

@Component({
  selector: "app-appointment-details",
  standalone: true,
  imports: [StatusBadgeComponent],
  template: `
    <section class="space-y-4" aria-label="Appointment information">
      <div class="grid grid-cols-2 gap-3 text-xs">
        <div>
          <span class="text-slate-400 block mb-0.5">Patient</span>
          <span class="font-bold text-slate-900 dark:text-white text-sm">
            {{ appointment().patientName }}
          </span>
          <span class="text-[11px] text-slate-500 block">
            MRN: {{ appointment().medicalRecordNumber || "N/A" }}
          </span>
        </div>
        <div>
          <span class="text-slate-400 block mb-0.5">Consulting doctor</span>
          <span class="font-bold text-slate-900 dark:text-white text-sm">
            {{ appointment().doctorName }}
          </span>
          <span class="text-[11px] text-indigo-600 block">
            {{ appointment().specialization }}
          </span>
        </div>
        <div>
          <span class="text-slate-400 block mb-0.5">Scheduled date</span>
          <span class="font-semibold text-slate-800 dark:text-slate-200">
            {{ formatDate(appointment().appointmentDate) }}
          </span>
        </div>
        <div>
          <span class="text-slate-400 block mb-0.5">Scheduled time</span>
          <span
            class="font-semibold text-slate-800 dark:text-slate-200 font-mono"
          >
            {{ formatSlot(appointment().timeSlot) }}
          </span>
        </div>
        <div class="col-span-2">
          <span class="text-slate-400 block mb-0.5">Status</span>
          <app-status-badge
            type="appointment"
            [status]="appointment().status"
            size="sm"
          ></app-status-badge>
        </div>
      </div>

      <div class="pt-2 border-t border-slate-100 dark:border-slate-800">
        <span class="text-slate-400 block mb-0.5">Reason for visit</span>
        <p class="text-slate-700 dark:text-slate-300">
          {{ appointment().reason || "General follow-up" }}
        </p>
      </div>

      <div>
        <span class="text-slate-400 block mb-0.5">Clinical notes</span>
        <p
          [class]="
            'whitespace-pre-wrap ' +
            (appointment().notes
              ? 'text-slate-700 dark:text-slate-300'
              : 'text-slate-400 dark:text-slate-500')
          "
        >
          {{ appointment().notes || "No notes recorded." }}
        </p>
      </div>
    </section>
  `,
})
export class AppointmentDetailsComponent {
  readonly appointment = input.required<AppointmentDto>();
  private readonly settingsService = inject(SettingsService);

  formatDate(date: string): string {
    return formatDateByPattern(
      date,
      this.settingsService.dateFormat(),
      this.settingsService.timeZone(),
    );
  }

  formatSlot(slot: string): string {
    return formatTimeSlot(
      slot,
      this.settingsService.timeFormat(),
      this.settingsService.timeZone(),
    );
  }
}
