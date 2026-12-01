import { HttpInterceptorFn, HttpErrorResponse } from "@angular/common/http";
import { inject } from "@angular/core";
import { catchError, switchMap, throwError } from "rxjs";
import { Router } from "@angular/router";
import { AuthService } from "../services/auth.service";
import { API_BASE_URL } from "../tokens/api.tokens";

const SAFE_HTTP_METHODS = new Set(["GET", "HEAD", "OPTIONS", "TRACE"]);

function readCookie(name: string): string | null {
  if (typeof document === "undefined" || !document.cookie) {
    return null;
  }

  const prefix = `${name}=`;
  for (const part of document.cookie.split(";")) {
    const trimmed = part.trim();
    if (trimmed.startsWith(prefix)) {
      try {
        return decodeURIComponent(trimmed.slice(prefix.length));
      } catch {
        return trimmed.slice(prefix.length);
      }
    }
  }

  return null;
}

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

function isAuthLifecycleRequest(url: string): boolean {
  return (
    url.includes("/auth/login") ||
    url.includes("/auth/register") ||
    url.includes("/auth/refresh") ||
    url.includes("/auth/logout") ||
    url.includes("/auth/csrf-token")
  );
}

export const authInterceptor: HttpInterceptorFn = (req, next) => {
  const router = inject(Router);
  const authService = inject(AuthService);
  const apiBaseUrl = inject(API_BASE_URL);

  const isTrustedApi = isTrustedApiRequest(req.url, apiBaseUrl);
  if (!isTrustedApi) {
    return next(req);
  }

  const cloneWithSecurityHeaders = () => {
    const correlationId =
      req.headers.get("X-Correlation-ID") ||
      (typeof crypto !== "undefined" && typeof crypto.randomUUID === "function"
        ? crypto.randomUUID()
        : `req-${Date.now()}-${Math.random().toString(36).substring(2, 9)}`);

    const headers: Record<string, string> = {
      "X-Correlation-ID": correlationId,
    };

    if (!SAFE_HTTP_METHODS.has(req.method.toUpperCase())) {
      const xsrfToken = readCookie("XSRF-TOKEN");
      if (xsrfToken && !req.headers.has("X-XSRF-TOKEN")) {
        headers["X-XSRF-TOKEN"] = xsrfToken;
      }
    }

    return req.clone({
      withCredentials: true,
      setHeaders: headers,
    });
  };

  return next(cloneWithSecurityHeaders()).pipe(
    catchError((error: HttpErrorResponse) => {
      const skipRefresh =
        isAuthLifecycleRequest(req.url) ||
        (req.url.includes("/auth/me") && !authService.isAuthenticated());

      if (error.status === 401 && !skipRefresh) {
        return authService.refreshSession().pipe(
          switchMap((refreshed) => {
            if (refreshed) {
              return next(cloneWithSecurityHeaders());
            }

            authService.clearSession();
            if (router.url !== "/login") {
              router.navigate(["/login"]);
            }
            return throwError(() => error);
          }),
          catchError((refreshErr) => {
            authService.clearSession();
            if (router.url !== "/login") {
              router.navigate(["/login"]);
            }
            return throwError(() => refreshErr);
          }),
        );
      }

      return throwError(() => error);
    }),
  );
};
