import {
  ApplicationConfig,
  inject,
  provideAppInitializer,
  provideZoneChangeDetection,
} from "@angular/core";
import {
  provideRouter,
  withComponentInputBinding,
  withPreloading,
  PreloadAllModules,
} from "@angular/router";
import {
  provideHttpClient,
  withInterceptors,
  withNoXsrfProtection,
} from "@angular/common/http";
import { routes } from "./app.routes";
import { authInterceptor } from "./core/interceptors/auth.interceptor";
import { AuthService } from "./core/services/auth.service";
import { API_BASE_URL } from "./core/tokens/api.tokens";
import { environment } from "../environments/environment";

export const appConfig: ApplicationConfig = {
  providers: [
    provideZoneChangeDetection({
      eventCoalescing: true,
      runCoalescing: true,
    }),
    provideRouter(
      routes,
      withComponentInputBinding(),
      withPreloading(PreloadAllModules),
    ),
    provideHttpClient(
      withNoXsrfProtection(),
      withInterceptors([authInterceptor]),
    ),
    provideAppInitializer(() => inject(AuthService).hydrateSession()),
    // Single configurable base URL for the entire application:
    {
      provide: API_BASE_URL,
      useValue: environment.apiBaseUrl, // configurable here in app.config.ts or via environment
    },
  ],
};
