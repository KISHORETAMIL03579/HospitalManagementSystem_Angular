import { Injectable, inject } from "@angular/core";
import { HttpClient, HttpParams } from "@angular/common/http";
import { Observable } from "rxjs";
import { AdminUserDto } from "../models/auth.models";
import { API_BASE_URL } from "../tokens/api.tokens";

@Injectable({
  providedIn: "root",
})
export class AdminUserService {
  private readonly http = inject(HttpClient);
  private readonly baseUrl = inject(API_BASE_URL);

  getAdminUsers(params?: {
    search?: string;
    roleId?: number;
    isActive?: boolean;
  }): Observable<AdminUserDto[]> {
    let httpParams = new HttpParams();
    if (params?.search) httpParams = httpParams.set("search", params.search);
    if (params?.roleId !== undefined) {
      httpParams = httpParams.set("roleId", params.roleId.toString());
    }
    if (params?.isActive !== undefined) {
      httpParams = httpParams.set("isActive", params.isActive.toString());
    }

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

  changeUserRole(userId: number, roleId: number): Observable<AdminUserDto> {
    return this.http.put<AdminUserDto>(
      `${this.baseUrl}/admin/users/${userId}/role`,
      { roleId },
    );
  }

  toggleUserStatus(id: number, isActive: boolean): Observable<AdminUserDto> {
    return this.http.patch<AdminUserDto>(
      `${this.baseUrl}/admin/users/${id}/status`,
      { isActive },
    );
  }

  deleteAdminUser(id: number): Observable<{ message: string }> {
    return this.http.delete<{ message: string }>(
      `${this.baseUrl}/admin/users/${id}`,
    );
  }
}
