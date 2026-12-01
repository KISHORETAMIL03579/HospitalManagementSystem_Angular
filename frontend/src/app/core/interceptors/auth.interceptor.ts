import { HttpInterceptorFn, HttpErrorResponse } from "@angular/common/http";
import { inject } from "@angular/core";
import { catchError, throwError } from "rxjs";
import { Router } from "@angular/router";
import { AuthService } from "../services/auth.service";
import { API_BASE_URL } from "../tokens/api.tokens";

function isTrustedApiRequest(requestUrl: string, apiBaseUrl: string): boolean {
  if (typeof window === "undefined" || !window.location?.origin) {
    return false;
  }

  try {
    const appOrigin = window.location.origin;
    const trustedBase = new URL(apiBaseUrl, appOrigin);
    const targetUrl = new URL(requestUrl, appOrigin);

    if (targetUrl.origin !== trustedBase.origin) {
      return false;
    }

    const normalizedBasePath = trustedBase.pathname.replace(/\/+$/, "");
    if (!normalizedBasePath) {
      return targetUrl.pathname.startsWith("/api/");
    }

    return (
      targetUrl.pathname === normalizedBasePath ||
      targetUrl.pathname.startsWith(`${normalizedBasePath}/`)
    );
  } catch {
    return false;
  }
}

export const authInterceptor: HttpInterceptorFn = (req, next) => {
  const router = inject(Router);
  const authService = inject(AuthService);
  const apiBaseUrl = inject(API_BASE_URL);

  const isTrustedApi = isTrustedApiRequest(req.url, apiBaseUrl);
  if (!isTrustedApi) {
    return next(req);
  }

  const token = authService.token() || localStorage.getItem("hms_token");

  const correlationId =
    req.headers.get("X-Correlation-ID") ||
    (typeof crypto !== "undefined" && typeof crypto.randomUUID === "function"
      ? crypto.randomUUID()
      : `req-${Date.now()}-${Math.random().toString(36).substring(2, 9)}`);

  const authReq = req.clone({
    setHeaders: {
      "X-Correlation-ID": correlationId,
      ...(token ? { Authorization: `Bearer ${token}` } : {}),
    },
  });

  return next(authReq).pipe(
    catchError((error: HttpErrorResponse) => {
      const isAuthEndpoint =
        req.url.includes("/auth/login") || req.url.includes("/auth/refresh");

      if (error.status === 401 && !isAuthEndpoint) {
        authService.clearSession();
        if (router.url !== "/login") {
          router.navigate(["/login"]);
        }
      }

      return throwError(() => error);
    }),
  );
};
