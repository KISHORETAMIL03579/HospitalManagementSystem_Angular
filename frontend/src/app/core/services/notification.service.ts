import { Injectable, inject, signal, computed, effect } from "@angular/core";
import { AuthService } from "./auth.service";
import {
  NotificationItem,
  NotificationPreferences,
} from "../models/notification.models";

const DEFAULT_PREFERENCES: NotificationPreferences = {
  emailAlerts: true,
  inAppAlerts: true,
  soundEnabled: false,
  categories: {
    Staff: true,
    Appointments: true,
    Patients: true,
    System: true,
    Laboratory: true,
    Pharmacy: true,
    Billing: true,
    Clinical: true,
  },
};

@Injectable({
  providedIn: "root",
})
export class NotificationService {
  private authService = inject(AuthService);

  readonly notifications = signal<NotificationItem[]>([]);
  readonly preferences = signal<NotificationPreferences>(DEFAULT_PREFERENCES);
  readonly loading = signal<boolean>(false);
  readonly error = signal<string | null>(null);

  readonly activeList = computed(() => {
    return this.notifications().filter((n) => !n.isArchived);
  });

  readonly archivedList = computed(() => {
    return this.notifications().filter((n) => n.isArchived);
  });

  readonly unreadCount = computed(() => {
    return this.activeList().filter((n) => !n.isRead).length;
  });

  readonly urgentCount = computed(() => {
    return this.activeList().filter((n) => !n.isRead && n.priority === "Urgent")
      .length;
  });

  private get storageKey(): string {
    const user = this.authService.currentUser();
    return `careflow_notifications_${user?.userId || user?.username || "default"}`;
  }

  private get prefsKey(): string {
    const user = this.authService.currentUser();
    return `careflow_notif_prefs_${user?.userId || user?.username || "default"}`;
  }

  constructor() {
    this.initNotifications();

    effect(() => {
      // Re-initialize notification state when active user changes
      this.authService.currentUser();
      this.initNotifications();
    });
  }

  initNotifications(): void {
    const user = this.authService.currentUser();
    if (!user || !this.authService.isAuthenticated()) {
      this.notifications.set([]);
      this.preferences.set(DEFAULT_PREFERENCES);
      this.loading.set(false);
      this.error.set(null);
      return;
    }

    if (typeof localStorage === "undefined") {
      this.notifications.set([]);
      this.loading.set(false);
      return;
    }

    this.loading.set(true);
    this.error.set(null);

    try {
      const cached = localStorage.getItem(this.storageKey);
      if (cached) {
        const parsed = JSON.parse(cached);
        this.notifications.set(Array.isArray(parsed) ? parsed : []);
      } else {
        this.notifications.set([]);
      }

      const cachedPrefs = localStorage.getItem(this.prefsKey);
      if (cachedPrefs) {
        const parsedPrefs = JSON.parse(cachedPrefs);
        this.preferences.set(
          parsedPrefs && typeof parsedPrefs === "object"
            ? { ...DEFAULT_PREFERENCES, ...parsedPrefs }
            : DEFAULT_PREFERENCES,
        );
      } else {
        this.preferences.set(DEFAULT_PREFERENCES);
      }
    } catch {
      this.notifications.set([]);
      this.preferences.set(DEFAULT_PREFERENCES);
      this.error.set("Unable to load notifications.");
    } finally {
      this.loading.set(false);
    }
  }

  private persist(): void {
    if (
      typeof localStorage === "undefined" ||
      !this.authService.currentUser()
    ) {
      return;
    }
    try {
      localStorage.setItem(
        this.storageKey,
        JSON.stringify(this.notifications()),
      );
      localStorage.setItem(this.prefsKey, JSON.stringify(this.preferences()));
    } catch {
      this.error.set("Unable to save notification state.");
    }
  }

  markAsRead(id: string): void {
    this.notifications.update((list) =>
      list.map((n) => (n.id === id ? { ...n, isRead: true } : n)),
    );
    this.persist();
  }

  markAsUnread(id: string): void {
    this.notifications.update((list) =>
      list.map((n) => (n.id === id ? { ...n, isRead: false } : n)),
    );
    this.persist();
  }

  markAllAsRead(): void {
    this.notifications.update((list) =>
      list.map((n) => ({ ...n, isRead: true })),
    );
    this.persist();
  }

  archiveNotification(id: string): void {
    this.notifications.update((list) =>
      list.map((n) => (n.id === id ? { ...n, isArchived: true } : n)),
    );
    this.persist();
  }

  unarchiveNotification(id: string): void {
    this.notifications.update((list) =>
      list.map((n) => (n.id === id ? { ...n, isArchived: false } : n)),
    );
    this.persist();
  }

  deleteNotification(id: string): void {
    this.notifications.update((list) => list.filter((n) => n.id !== id));
    this.persist();
  }

  clearAllRead(): void {
    this.notifications.update((list) => list.filter((n) => !n.isRead));
    this.persist();
  }

  updatePreferences(newPrefs: Partial<NotificationPreferences>): void {
    this.preferences.update((prev) => ({
      ...prev,
      ...newPrefs,
      categories: {
        ...prev.categories,
        ...newPrefs.categories,
      },
    }));
    this.persist();
  }
}
