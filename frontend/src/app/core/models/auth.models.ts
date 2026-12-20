export enum UserRole {
  Admin = 100,
  HospitalManager = 90,
  Doctor = 80,
  Pharmacist = 75,
  LabTechnician = 70,
  Nurse = 60,
  Receptionist = 40,
  Patient = 20,
}

const ROLE_LEVELS: Record<string, UserRole> = {
  admin: UserRole.Admin,
  hospitalmanager: UserRole.HospitalManager,
  doctor: UserRole.Doctor,
  pharmacist: UserRole.Pharmacist,
  labtechnician: UserRole.LabTechnician,
  labtech: UserRole.LabTechnician,
  nurse: UserRole.Nurse,
  receptionist: UserRole.Receptionist,
  patient: UserRole.Patient,
};

const ROLE_NAMES_BY_LEVEL: Record<number, string> = {
  [UserRole.Admin]: "admin",
  [UserRole.HospitalManager]: "hospitalmanager",
  [UserRole.Doctor]: "doctor",
  [UserRole.Pharmacist]: "pharmacist",
  [UserRole.LabTechnician]: "labtechnician",
  [UserRole.Nurse]: "nurse",
  [UserRole.Receptionist]: "receptionist",
  [UserRole.Patient]: "patient",
};

export function normalizeRoleName(
  roleOrLevel: UserRole | string | number | null | undefined,
): string {
  if (roleOrLevel === null || roleOrLevel === undefined) return "";
  if (typeof roleOrLevel === "number") {
    return ROLE_NAMES_BY_LEVEL[roleOrLevel] ?? "";
  }

  const normalized = String(roleOrLevel)
    .trim()
    .toLowerCase()
    .replace(/[\s_-]/g, "");
  if (/^\d+$/.test(normalized)) {
    return ROLE_NAMES_BY_LEVEL[Number(normalized)] ?? "";
  }

  return ROLE_LEVELS[normalized] === undefined
    ? ""
    : normalized === "labtech"
      ? "labtechnician"
      : normalized;
}

export function normalizeRoleToLevel(
  roleOrLevel: UserRole | string | number | null | undefined,
): number {
  const normalizedRole = normalizeRoleName(roleOrLevel);
  if (normalizedRole) return ROLE_LEVELS[normalizedRole];
  if (roleOrLevel === null || roleOrLevel === undefined) return 0;
  return Number(String(roleOrLevel).trim()) || 0;
}

export interface RoleDto {
  roleId: number;
  name: string;
  description?: string;
  level: number;
  parentRoleId?: number;
  permissions: string[];
}

export interface UserDto {
  userId: number;
  username: string;
  email: string;
  fullName: string;
  employeeId?: string;
  phone?: string;
  role: UserRole | string | number;
  roleName: string;
  hierarchyLevel: number;
  permissions: string[];
  lastLoginAt?: string;
  timeFormat?: "Hour12" | "Hour24" | 12 | 24;
  timeZone?: string;
  language?: string;
}

export function formatRoleDisplay(
  roleName?: string | null,
  role?: UserRole | string | number | null,
): string {
  const raw = String(roleName ?? "").trim();
  const levelOrName =
    /^\d+$/.test(raw) || !raw ? String(role ?? raw).trim() : raw;
  const key = levelOrName.toLowerCase().replace(/[\s_-]/g, "");

  const displayMap: Record<string, string> = {
    admin: "Admin",
    "100": "Admin",
    hospitalmanager: "Hospital Manager",
    "90": "Hospital Manager",
    doctor: "Doctor",
    "80": "Doctor",
    pharmacist: "Pharmacist",
    "75": "Pharmacist",
    labtechnician: "Lab Technician",
    labtech: "Lab Technician",
    "70": "Lab Technician",
    nurse: "Nurse",
    "60": "Nurse",
    receptionist: "Receptionist",
    "40": "Receptionist",
    patient: "Patient",
    "20": "Patient",
  };

  return displayMap[key] || raw || "Staff";
}

export interface AuthResponse {
  token?: string;
  refreshToken?: string;
  expiresAt: string;
  user: UserDto;
}

export interface LoginRequest {
  usernameOrEmail: string;
  password: string;
}

export interface RegisterUserRequest {
  username: string;
  email: string;
  password: string;
  fullName: string;
  role: UserRole;
}

export interface SubmitStaffRegistrationRequest {
  fullName: string;
  username: string;
  email: string;
  password: string;
  confirmPassword: string;
  employeeId?: string;
  invitationCode: string;
}

export interface UpdateProfileRequest {
  fullName: string;
  email: string;
  phone?: string;
  timeFormat?: number;
  timeZone?: string;
  language?: string;
}

export interface ChangePasswordRequest {
  currentPassword: string;
  newPassword: string;
  confirmPassword?: string;
}

export interface AdminUserDto {
  userId: number;
  fullName: string;
  email: string;
  username: string;
  employeeId?: string;
  phone?: string;
  roleId: number;
  role?: number | string;
  roleName: string;
  roleEnum: number;
  isActive: boolean;
  lastLoginAt?: string;
  createdAt: string;
}

export type RegistrationStatusType =
  | 0
  | 1
  | 2
  | "Pending"
  | "Approved"
  | "Rejected"
  | "pending"
  | "approved"
  | "rejected";

export interface StaffRegistrationRequest {
  id: number;
  requestId?: number;
  fullName: string;
  email: string;
  username: string;
  employeeId?: string;
  departmentId?: number;
  departmentName?: string;
  requestedRoleId: number;
  requestedRoleName: string;
  invitationCode: string;
  status: RegistrationStatusType;
  submittedAt: string;
  reviewedAt?: string;
  reviewedByName?: string;
  rejectionReason?: string;
  emailStatus?: 0 | 1 | 2 | 3 | 4 | 5 | string | null;
  lastEmailAttempt?: string;
  emailErrorMessage?: string;
  emailLogId?: number;
}

export const isPendingStatus = (
  status: RegistrationStatusType | undefined | null,
): boolean => status === 0 || String(status).toLowerCase() === "pending";

export const isApprovedStatus = (
  status: RegistrationStatusType | undefined | null,
): boolean => status === 1 || String(status).toLowerCase() === "approved";

export const isRejectedStatus = (
  status: RegistrationStatusType | undefined | null,
): boolean => status === 2 || String(status).toLowerCase() === "rejected";
