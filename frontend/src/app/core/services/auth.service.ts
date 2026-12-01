import { Injectable, inject, signal, computed } from "@angular/core";
import { HttpClient, HttpParams } from "@angular/common/http";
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
  AdminUserDto,
  StaffRegistrationRequest,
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
    return !this.isPatient();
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

  ensureCsrfToken(): Observable<void> {
    return this.http
      .get<{ csrfToken: string }>(`${this.baseUrl}/auth/csrf-token`, {
        withCredentials: true,
      })
      .pipe(map(() => void 0));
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

  refreshCurrentUser(): void {
    this.getCurrentUser().subscribe({
      next: (user) => {
        const userRecord = user as UserDto & { isActive?: boolean };
        if (userRecord?.isActive === false) {
          this.clearSession();
          return;
        }
        this.currentUser.set(user);
      },
      error: (err) => {
        if (err?.status === 401) {
          this.clearSession();
        }
      },
    });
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

  getCurrentUser(): Observable<UserDto> {
    return this.http.get<UserDto>(`${this.baseUrl}/auth/me`, {
      withCredentials: true,
    });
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

  // --- Admin User Management Endpoints ---
  getAllAdminUsers(params?: {
    search?: string;
    roleId?: number;
    isActive?: boolean;
  }): Observable<AdminUserDto[]> {
    let httpParams = new HttpParams();
    if (params?.search) httpParams = httpParams.set("search", params.search);
    if (params?.roleId)
      httpParams = httpParams.set("roleId", params.roleId.toString());
    if (params?.isActive !== undefined)
      httpParams = httpParams.set("isActive", params.isActive.toString());

    return this.http.get<AdminUserDto[]>(`${this.baseUrl}/admin/users`, {
      params: httpParams,
    });
  }

  createAdminUser(data: {
    fullName: string;
    email: string;
    username: string;
    password: string;
    roleId: number;
    employeeId?: string;
    phone?: string;
  }): Observable<AdminUserDto> {
    return this.http.post<AdminUserDto>(`${this.baseUrl}/admin/users`, data);
  }

  updateAdminUser(
    id: number,
    data: {
      fullName: string;
      email: string;
      employeeId?: string;
      phone?: string;
      password?: string;
      roleId: number;
    },
  ): Observable<AdminUserDto> {
    return this.http.put<AdminUserDto>(
      `${this.baseUrl}/admin/users/${id}`,
      data,
    );
  }

  updateAdminUserRole(id: number, roleId: number): Observable<AdminUserDto> {
    return this.http.put<AdminUserDto>(
      `${this.baseUrl}/admin/users/${id}/role`,
      { roleId },
    );
  }

  changeUserRole(userId: number, roleId: number): Observable<AdminUserDto> {
    return this.updateAdminUserRole(userId, roleId);
  }

  toggleAdminUserStatus(
    id: number,
    isActive: boolean,
  ): Observable<AdminUserDto> {
    return this.http.patch<AdminUserDto>(
      `${this.baseUrl}/admin/users/${id}/status`,
      { isActive },
    );
  }

  toggleUserStatus(id: number, isActive: boolean): Observable<AdminUserDto> {
    return this.toggleAdminUserStatus(id, isActive);
  }

  getAdminUsers(params?: {
    search?: string;
    roleId?: number;
    isActive?: boolean;
  }): Observable<AdminUserDto[]> {
    return this.getAllAdminUsers(params);
  }

  deleteAdminUser(id: number): Observable<{ message: string }> {
    return this.http.delete<{ message: string }>(
      `${this.baseUrl}/admin/users/${id}`,
    );
  }

  // --- Staff Registration & Onboarding Endpoints ---
  submitStaffRegistration(data: any): Observable<StaffRegistrationRequest> {
    return this.http.post<StaffRegistrationRequest>(
      `${this.baseUrl}/staff-registration/requests`,
      data,
    );
  }

  getStaffRequests(status?: number): Observable<StaffRegistrationRequest[]> {
    let httpParams = new HttpParams();
    if (status !== undefined)
      httpParams = httpParams.set("status", status.toString());

    return this.http.get<StaffRegistrationRequest[]>(
      `${this.baseUrl}/admin/staff-registration/requests`,
      { params: httpParams },
    );
  }

  getStaffRequestById(id: number): Observable<StaffRegistrationRequest> {
    return this.http.get<StaffRegistrationRequest>(
      `${this.baseUrl}/admin/staff-registration/requests/${id}`,
    );
  }

  approveStaffRequest(
    requestId: number,
    data: { authorizedRoleId?: number; notes?: string } | number,
  ): Observable<StaffRegistrationRequest> {
    const payload =
      typeof data === "number" ? { authorizedRoleId: data } : data;
    return this.http.post<StaffRegistrationRequest>(
      `${this.baseUrl}/admin/staff-registration/requests/${requestId}/approve`,
      payload,
    );
  }

  rejectStaffRequest(
    requestId: number,
    reason: string,
  ): Observable<StaffRegistrationRequest> {
    return this.http.post<StaffRegistrationRequest>(
      `${this.baseUrl}/admin/staff-registration/requests/${requestId}/reject`,
      { reason },
    );
  }

  updateStaffRequest(
    requestId: number,
    data: {
      fullName?: string;
      email?: string;
      employeeId?: string;
      requestedRoleId?: number;
      departmentId?: number;
      status?: number;
      rejectionReason?: string;
    },
  ): Observable<StaffRegistrationRequest> {
    return this.http.put<StaffRegistrationRequest>(
      `${this.baseUrl}/admin/staff-registration/requests/${requestId}`,
      data,
    );
  }

  retryStaffEmail(requestId: number): Observable<StaffRegistrationRequest> {
    return this.http.post<StaffRegistrationRequest>(
      `${this.baseUrl}/admin/staff-registration/requests/${requestId}/retry-email`,
      {},
    );
  }

  getRegistrationStatus(email: string): Observable<StaffRegistrationRequest> {
    const params = new HttpParams().set("email", email);
    return this.http.get<StaffRegistrationRequest>(
      `${this.baseUrl}/staff-registration/status`,
      { params },
    );
  }
}
