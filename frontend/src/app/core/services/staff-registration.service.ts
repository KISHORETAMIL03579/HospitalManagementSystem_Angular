import { Injectable, inject } from "@angular/core";
import { HttpClient, HttpParams } from "@angular/common/http";
import { Observable } from "rxjs";
import {
  StaffRegistrationRequest,
  SubmitStaffRegistrationRequest,
} from "../models/auth.models";
import { API_BASE_URL } from "../tokens/api.tokens";

@Injectable({
  providedIn: "root",
})
export class StaffRegistrationService {
  private readonly http = inject(HttpClient);
  private readonly baseUrl = inject(API_BASE_URL);

  submitStaffRegistration(
    data: SubmitStaffRegistrationRequest,
  ): Observable<StaffRegistrationRequest> {
    return this.http.post<StaffRegistrationRequest>(
      `${this.baseUrl}/staff-registration/requests`,
      data,
    );
  }

  getStaffRequests(status?: number): Observable<StaffRegistrationRequest[]> {
    let params = new HttpParams();
    if (status !== undefined) {
      params = params.set("status", status.toString());
    }

    return this.http.get<StaffRegistrationRequest[]>(
      `${this.baseUrl}/admin/staff-registration/requests`,
      { params },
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
