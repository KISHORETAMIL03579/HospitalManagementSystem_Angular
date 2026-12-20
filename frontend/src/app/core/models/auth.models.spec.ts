import { describe, expect, it } from "vitest";
import {
  normalizeRoleName,
  normalizeRoleToLevel,
  UserRole,
} from "./auth.models";

describe("role normalization", () => {
  it("normalizes name aliases and numeric role levels consistently", () => {
    expect(normalizeRoleName(" Hospital_Manager ")).toBe("hospitalmanager");
    expect(normalizeRoleName("Lab Tech")).toBe("labtechnician");
    expect(normalizeRoleName(90)).toBe("hospitalmanager");
    expect(normalizeRoleToLevel("lab_technician")).toBe(UserRole.LabTechnician);
    expect(normalizeRoleToLevel("20")).toBe(UserRole.Patient);
  });

  it("returns no role for unknown names and preserves unknown numeric levels", () => {
    expect(normalizeRoleName("unknown-role")).toBe("");
    expect(normalizeRoleToLevel("unknown-role")).toBe(0);
    expect(normalizeRoleToLevel(55)).toBe(55);
  });
});
