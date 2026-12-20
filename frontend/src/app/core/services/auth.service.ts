import { Injectable, inject, signal, computed } from "@angular/core";
import { HttpClient } from "@angular/common/http";
import { Router } from "@angular/router";
import {
  Observable,
  tap,
  catchError,
  throwError,
  shareReplay,
  finalize,
  map,
  of,
  firstValueFrom,
} from "rxjs";
import {
  AuthResponse,
  LoginRequest,
  RegisterUserRequest,
  RoleDto,
  UserDto,
  UpdateProfileRequest,
  ChangePasswordRequest,
  RegistrationStatusType,
  isPendingStatus,
  isRejectedStatus,
} from "../models/auth.models";

import { API_BASE_URL } from "../tokens/api.tokens";

@Injectable({
  providedIn: "root",
})
export class AuthService {
  private http = inject(HttpClient);
  private router = inject(Router);
  private readonly baseUrl = inject(API_BASE_URL);

  private static readonly COOKIE_MODE_HEADERS = { "X-Auth-Mode": "cookie" };

  // Signals — session state stays strictly in memory (HttpOnly cookies hold credentials)
  readonly currentUser = signal<UserDto | null>(null);
  readonly isLoading = signal<boolean>(false);

  // Authenticated state is tied to the server-verified user signal
  readonly isAuthenticated = computed(() => !!this.currentUser());

  private hydrationPromise: Promise<void> | null = null;
  private inFlightRefresh$: Observable<boolean> | null = null;

  readonly userRoleName = computed(() => {
    const user = this.currentUser();
    return (user?.roleName || user?.role || "")
      .toString()
      .toLowerCase()
      .replace(/[\s_-]/g, "");
  });

  readonly isPatient = computed(() => {
    const user = this.currentUser();
    const role = this.userRoleName();
    return (
      role === "patient" || user?.hierarchyLevel === 20 || user?.role === 20
    );
  });

  readonly isStaff = computed(() => {
    return this.isAuthenticated() && !this.isPatient();
  });

  readonly isAdmin = computed(() => {
    const user = this.currentUser();
    const role = this.userRoleName();
    return (
      role === "admin" ||
      role === "hospitalmanager" ||
      (user?.hierarchyLevel ?? 0) >= 90
    );
  });

  private purgeLegacyAuthStorage(): void {
    if (typeof localStorage === "undefined") {
      return;
    }

    localStorage.removeItem("hms_token");
    localStorage.removeItem("hms_refresh_token");
    localStorage.removeItem("hms_user");
  }

  hydrateSession(): Promise<void> {
    if (this.hydrationPromise) {
      return this.hydrationPromise;
    }

    this.purgeLegacyAuthStorage();

    this.hydrationPromise = (async () => {
      try {
        const session = await firstValueFrom(
          this.http.get<{
            authenticated: boolean;
            canRefresh: boolean;
            user: (UserDto & { isActive?: boolean }) | null;
          }>(`${this.baseUrl}/auth/session`, { withCredentials: true }),
        );

        if (
          session.authenticated &&
          session.user &&
          session.user.isActive !== false
        ) {
          this.currentUser.set(session.user);
          return;
        }

        if (session.canRefresh) {
          const refreshed = await firstValueFrom(this.refreshSession());
          if (refreshed) {
            return;
          }
        }

        this.clearSession();
      } catch {
        this.clearSession();
      }
    })();

    return this.hydrationPromise;
  }

  clearSession(): void {
    this.purgeLegacyAuthStorage();
    if (typeof localStorage !== "undefined") {
      for (let i = localStorage.length - 1; i >= 0; i--) {
        const key = localStorage.key(i);
        if (key?.startsWith("careflow_notifications_")) {
          localStorage.removeItem(key);
        }
      }
    }
    this.currentUser.set(null);
    this.roles$ = undefined;
    this.hydrationPromise = null;
  }

  private canEstablishSession(
    res: AuthResponse | null | undefined,
  ): res is AuthResponse {
    if (!res?.user) {
      return false;
    }

    const userRecord = res.user as UserDto & {
      isActive?: boolean;
      status?: RegistrationStatusType | string | number;
      approvalStatus?: RegistrationStatusType | string | number;
    };

    if (userRecord.isActive === false) {
      return false;
    }

    const statusValue = userRecord.approvalStatus ?? userRecord.status;
    if (statusValue !== undefined && statusValue !== null) {
      const normalized = String(statusValue).trim().toLowerCase();
      if (
        isPendingStatus(statusValue as RegistrationStatusType) ||
        isRejectedStatus(statusValue as RegistrationStatusType) ||
        normalized === "inactive" ||
        normalized === "disabled"
      ) {
        return false;
      }
    }

    return true;
  }

  private setSession(res: AuthResponse): boolean {
    if (!this.canEstablishSession(res)) {
      this.clearSession();
      return false;
    }

    this.purgeLegacyAuthStorage();
    this.currentUser.set(res.user);
    return true;
  }

  login(credentials: LoginRequest): Observable<AuthResponse> {
    this.isLoading.set(true);
    return this.http
      .post<AuthResponse>(`${this.baseUrl}/auth/login`, credentials, {
        headers: AuthService.COOKIE_MODE_HEADERS,
        withCredentials: true,
      })
      .pipe(
        tap((res) => {
          this.setSession(res);
          this.isLoading.set(false);
        }),
        catchError((err) => {
          this.isLoading.set(false);
          return throwError(() => err);
        }),
      );
  }

  register(data: RegisterUserRequest): Observable<AuthResponse> {
    return this.http
      .post<AuthResponse>(`${this.baseUrl}/auth/register`, data, {
        headers: AuthService.COOKIE_MODE_HEADERS,
        withCredentials: true,
      })
      .pipe(
        tap((res) => {
          this.setSession(res);
        }),
      );
  }

  private roles$?: Observable<RoleDto[]>;

  getRoles(forceRefresh = false): Observable<RoleDto[]> {
    if (!this.roles$ || forceRefresh) {
      this.roles$ = this.http
        .get<RoleDto[]>(`${this.baseUrl}/auth/roles`)
        .pipe(shareReplay({ bufferSize: 1, refCount: false }));
    }
    return this.roles$;
  }

  refreshSession(): Observable<boolean> {
    if (this.inFlightRefresh$) {
      return this.inFlightRefresh$;
    }

    this.inFlightRefresh$ = this.http
      .post<AuthResponse>(
        `${this.baseUrl}/auth/refresh`,
        {},
        {
          headers: AuthService.COOKIE_MODE_HEADERS,
          withCredentials: true,
        },
      )
      .pipe(
        map((res) => this.setSession(res)),
        catchError(() => {
          this.clearSession();
          return of(false);
        }),
        finalize(() => {
          this.inFlightRefresh$ = null;
        }),
        shareReplay({ bufferSize: 1, refCount: false }),
      );

    return this.inFlightRefresh$;
  }

  updateProfile(data: UpdateProfileRequest): Observable<UserDto> {
    return this.http
      .put<UserDto>(`${this.baseUrl}/auth/profile`, data, {
        withCredentials: true,
      })
      .pipe(
        tap((user) => {
          this.currentUser.set(user);
        }),
      );
  }

  changePassword(data: ChangePasswordRequest): Observable<{ message: string }> {
    return this.http.post<{ message: string }>(
      `${this.baseUrl}/auth/change-password`,
      data,
    );
  }

  forgotPassword(email: string): Observable<{ message: string }> {
    return this.http.post<{ message: string }>(
      `${this.baseUrl}/auth/forgot-password`,
      { email },
    );
  }

  resetPassword(data: {
    email: string;
    token: string;
    newPassword: string;
    confirmPassword: string;
  }): Observable<{ message: string }> {
    return this.http.post<{ message: string }>(
      `${this.baseUrl}/auth/reset-password`,
      data,
    );
  }

  logout(): void {
    this.http
      .post<{ message: string }>(
        `${this.baseUrl}/auth/logout`,
        {},
        {
          headers: AuthService.COOKIE_MODE_HEADERS,
          withCredentials: true,
        },
      )
      .pipe(
        catchError(() => of({ message: "Logged out." })),
        finalize(() => {
          this.clearSession();
          this.router.navigate(["/login"]);
        }),
      )
      .subscribe();
  }
}
