import { inject } from "@angular/core";
import { CanActivateFn, Router, ActivatedRouteSnapshot } from "@angular/router";
import { AuthService } from "../services/auth.service";
import { UserRole, normalizeRoleToLevel } from "../models/auth.models";

export const STAFF_ROLES = [
  UserRole.Admin,
  UserRole.HospitalManager,
  UserRole.Doctor,
  UserRole.Nurse,
  UserRole.Receptionist,
];

export const ADMIN_ROLES = [UserRole.Admin, UserRole.HospitalManager];

export const roleGuard: CanActivateFn = async (
  route: ActivatedRouteSnapshot,
) => {
  const authService = inject(AuthService);
  const router = inject(Router);

  await authService.hydrateSession();

  if (!authService.isAuthenticated()) {
    return router.createUrlTree(["/login"]);
  }

  const allowedRoles = route.data["roles"] as
    (UserRole | string | number)[] | undefined;
  if (!allowedRoles || allowedRoles.length === 0) {
    return true;
  }

  const user = authService.currentUser();
  if (!user) {
    return router.createUrlTree(["/"]);
  }

  const userLevel =
    normalizeRoleToLevel(user.role) ||
    (typeof user.hierarchyLevel === "number" ? user.hierarchyLevel : 0) ||
    normalizeRoleToLevel(user.roleName);
  const allowedLevels = allowedRoles.map(normalizeRoleToLevel);

  if (allowedLevels.includes(userLevel)) {
    return true;
  }

  return router.createUrlTree(["/"]);
};
