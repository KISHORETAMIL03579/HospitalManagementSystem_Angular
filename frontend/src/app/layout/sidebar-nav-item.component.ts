import {
  Component,
  ChangeDetectionStrategy,
  input,
  output,
} from "@angular/core";
import { RouterModule } from "@angular/router";
import { IconComponent } from "@shared/components/icon/icon.component";

export interface SidebarNavSubItem {
  label: string;
  path: string;
  icon: string;
  badge?: string;
}

export interface SidebarNavItem {
  label: string;
  path: string;
  icon: string;
  roles?: readonly string[];
  badge?: string;
  disabled?: boolean;
  children?: SidebarNavSubItem[];
}

@Component({
  selector: "app-sidebar-nav-item",
  standalone: true,
  imports: [RouterModule, IconComponent],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    @if (item().children && item().children!.length > 0) {
      <div class="space-y-0.5">
        <button
          type="button"
          (click)="toggleDropdown.emit()"
          [attr.aria-expanded]="isDropdownOpen()"
          [class]="
            'w-full h-10 flex items-center justify-between gap-3 rounded-lg px-3 py-2 text-sm font-medium transition-colors text-left cursor-pointer ' +
            (isAdminActive()
              ? 'bg-slate-800/90 text-white font-semibold'
              : 'text-slate-300 hover:bg-slate-800/80 hover:text-white')
          "
        >
          <span class="flex min-w-0 items-center gap-3">
            <app-icon
              [name]="item().icon"
              [size]="18"
              [className]="isAdminActive() ? 'text-blue-400' : 'text-slate-400'"
            ></app-icon>
            <span class="truncate">{{ item().label }}</span>
          </span>
          <span class="flex items-center gap-1.5 shrink-0 text-slate-400">
            @if (item().badge) {
              <span
                class="rounded border border-slate-700 bg-slate-800 px-1.5 py-0.5 text-[10px] font-bold text-slate-400"
              >
                {{ item().badge }}
              </span>
            }
            <app-icon
              [name]="isDropdownOpen() ? 'chevron-down' : 'chevron-right'"
              [size]="16"
            ></app-icon>
          </span>
        </button>
        @if (isDropdownOpen()) {
          <div
            class="ml-5 pl-3 border-l border-slate-700/80 space-y-0.5 py-0.5 animate-in fade-in slide-in-from-top-1 duration-150"
          >
            @for (sub of item().children!; track sub.path) {
              <a
                [routerLink]="sub.path"
                (click)="itemSelected.emit()"
                [class]="
                  'h-9 flex items-center justify-between gap-2.5 rounded-lg px-3 py-1.5 text-xs font-medium transition-colors cursor-pointer ' +
                  (isSubActiveFn()(sub.path)
                    ? 'bg-blue-600 text-white shadow-sm font-semibold'
                    : 'text-slate-300 hover:bg-slate-800/80 hover:text-white')
                "
              >
                <span class="flex min-w-0 items-center gap-2.5">
                  <app-icon
                    [name]="sub.icon"
                    [size]="16"
                    [className]="
                      isSubActiveFn()(sub.path)
                        ? 'text-white'
                        : 'text-slate-400'
                    "
                  ></app-icon>
                  <span class="truncate">{{ sub.label }}</span>
                </span>
                @if (sub.badge) {
                  <span
                    class="shrink-0 rounded border border-slate-700 bg-slate-800 px-1.5 py-0.5 text-[10px] font-bold text-slate-400"
                  >
                    {{ sub.badge }}
                  </span>
                }
              </a>
            }
          </div>
        }
      </div>
    } @else if (item().disabled || item().badge === "Soon") {
      <div
        role="link"
        aria-disabled="true"
        title="Coming soon"
        class="h-10 flex items-center justify-between gap-3 rounded-lg px-3 py-2 text-sm font-medium text-slate-500 opacity-60 cursor-not-allowed select-none"
      >
        <span class="flex min-w-0 items-center gap-3">
          <app-icon
            [name]="item().icon"
            [size]="18"
            className="text-slate-500"
          ></app-icon>
          <span class="truncate">{{ item().label }}</span>
        </span>
        @if (item().badge) {
          <span
            class="shrink-0 rounded-md border border-slate-700/80 bg-slate-800/70 px-1.5 py-0.5 text-[10px] font-semibold uppercase tracking-wide text-slate-400"
          >
            {{ item().badge }}
          </span>
        }
      </div>
    } @else {
      <a
        [routerLink]="item().path"
        (click)="itemSelected.emit()"
        [class]="
          'h-10 flex items-center justify-between gap-3 rounded-lg px-3 py-2 text-sm font-medium transition-colors cursor-pointer ' +
          (isRouteActiveFn()(item().path)
            ? 'bg-blue-600 text-white shadow-sm font-semibold'
            : 'text-slate-300 hover:bg-slate-800/80 hover:text-white')
        "
      >
        <span class="flex min-w-0 items-center gap-3">
          <app-icon
            [name]="item().icon"
            [size]="18"
            [className]="
              isRouteActiveFn()(item().path) ? 'text-white' : 'text-slate-400'
            "
          ></app-icon>
          <span class="truncate">{{ item().label }}</span>
        </span>
        @if (item().badge) {
          <span
            class="shrink-0 rounded border border-slate-700 bg-slate-800 px-1.5 py-0.5 text-[10px] font-bold text-slate-400"
          >
            {{ item().badge }}
          </span>
        }
      </a>
    }
  `,
})
export class SidebarNavItemComponent {
  readonly item = input.required<SidebarNavItem>();
  readonly isDropdownOpen = input<boolean>(false);
  readonly isAdminActive = input<boolean>(false);
  readonly isSubActiveFn = input.required<(path: string) => boolean>();
  readonly isRouteActiveFn = input.required<(path: string) => boolean>();

  readonly toggleDropdown = output<void>();
  readonly itemSelected = output<void>();
}
