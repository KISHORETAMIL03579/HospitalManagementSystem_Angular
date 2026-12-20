import { Injectable, inject } from "@angular/core";
import { HttpClient, HttpParams } from "@angular/common/http";
import { Observable } from "rxjs";
import {
  AppointmentDto,
  AppointmentCalendarRange,
  AppointmentPageQuery,
  AppointmentStatus,
  CreateAppointmentRequest,
  PagedAppointmentsResponse,
  UpdateAppointmentStatusRequest,
} from "../models/appointment.models";

import { API_BASE_URL } from "../tokens/api.tokens";

@Injectable({
  providedIn: "root",
})
export class AppointmentService {
  private http = inject(HttpClient);
  private readonly baseUrl = inject(API_BASE_URL);

  getAppointments(
    patientId?: number,
    doctorId?: number,
    date?: string,
  ): Observable<AppointmentDto[]> {
    let params = new HttpParams();
    if (patientId) params = params.set("patientId", patientId.toString());
    if (doctorId) params = params.set("doctorId", doctorId.toString());
    if (date) params = params.set("date", date);

    return this.http.get<AppointmentDto[]>(`${this.baseUrl}/appointments`, {
      params,
    });
  }

  getAppointmentsPage(
    query: AppointmentPageQuery,
  ): Observable<PagedAppointmentsResponse> {
    let params = new HttpParams()
      .set("page", query.page.toString())
      .set("pageSize", query.pageSize.toString());

    if (query.patientId !== undefined) {
      params = params.set("patientId", query.patientId.toString());
    }
    if (query.doctorId !== undefined) {
      params = params.set("doctorId", query.doctorId.toString());
    }
    if (query.date) params = params.set("date", query.date);
    if (query.search) params = params.set("search", query.search);
    if (query.status !== undefined) {
      params = params.set("status", query.status.toString());
    }
    if (query.sortBy) params = params.set("sortBy", query.sortBy);
    if (query.sortOrder) params = params.set("sortOrder", query.sortOrder);

    return this.http.get<PagedAppointmentsResponse>(
      `${this.baseUrl}/appointments/paged`,
      { params },
    );
  }

  getCalendarAppointments(
    range: AppointmentCalendarRange,
    doctorId?: number,
  ): Observable<AppointmentDto[]> {
    let params = new HttpParams()
      .set("startDate", range.startDate)
      .set("endDate", range.endDate);
    if (doctorId !== undefined) {
      params = params.set("doctorId", doctorId.toString());
    }

    return this.http.get<AppointmentDto[]>(
      `${this.baseUrl}/appointments/calendar`,
      { params },
    );
  }

  getAppointmentById(id: number): Observable<AppointmentDto> {
    return this.http.get<AppointmentDto>(`${this.baseUrl}/appointments/${id}`);
  }

  createAppointment(
    data: CreateAppointmentRequest,
  ): Observable<AppointmentDto> {
    return this.http.post<AppointmentDto>(`${this.baseUrl}/appointments`, data);
  }

  updateStatus(
    id: number,
    data: UpdateAppointmentStatusRequest,
  ): Observable<void> {
    return this.http.patch<void>(
      `${this.baseUrl}/appointments/${id}/status`,
      data,
    );
  }

  updateAppointmentStatus(
    id: number,
    status: AppointmentStatus | number,
    notes?: string,
  ): Observable<void> {
    return this.updateStatus(id, {
      status: status as AppointmentStatus,
      notes,
    });
  }
}
