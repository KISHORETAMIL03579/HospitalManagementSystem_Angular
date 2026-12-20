import { TestBed } from "@angular/core/testing";
import { Router } from "@angular/router";
import { afterEach, describe, expect, it, vi } from "vitest";
import { AuthService } from "@core/services/auth.service";
import { StaffRegistrationService } from "@core/services/staff-registration.service";
import { LoginFormComponent } from "./login-form.component";

describe("LoginFormComponent accessibility", () => {
  afterEach(() => {
    TestBed.resetTestingModule();
  });

  it("associates sign-in labels with their inputs", () => {
    TestBed.configureTestingModule({
      imports: [LoginFormComponent],
      providers: [
        { provide: AuthService, useValue: { login: vi.fn() } },
        {
          provide: StaffRegistrationService,
          useValue: { submitStaffRegistration: vi.fn() },
        },
        {
          provide: Router,
          useValue: { navigateByUrl: vi.fn(), navigate: vi.fn() },
        },
      ],
    });

    const fixture = TestBed.createComponent(LoginFormComponent);
    fixture.detectChanges();

    const usernameLabel = fixture.nativeElement.querySelector(
      'label[for="login-username"]',
    );
    const passwordLabel = fixture.nativeElement.querySelector(
      'label[for="login-password"]',
    );
    expect(usernameLabel?.textContent).toContain("Username or Work Email");
    expect(passwordLabel?.textContent).toContain("Password");
    expect(
      fixture.nativeElement.querySelector("#login-username"),
    ).not.toBeNull();
    expect(
      fixture.nativeElement.querySelector("#login-password"),
    ).not.toBeNull();
    fixture.destroy();
  });

  it("gives the password recovery overlay an accessible dialog name", () => {
    TestBed.configureTestingModule({
      imports: [LoginFormComponent],
      providers: [
        { provide: AuthService, useValue: { login: vi.fn() } },
        {
          provide: StaffRegistrationService,
          useValue: { submitStaffRegistration: vi.fn() },
        },
        {
          provide: Router,
          useValue: { navigateByUrl: vi.fn(), navigate: vi.fn() },
        },
      ],
    });

    const fixture = TestBed.createComponent(LoginFormComponent);
    fixture.componentInstance.isForgotModalOpen.set(true);
    fixture.detectChanges();

    const dialog = fixture.nativeElement.querySelector('[role="dialog"]');
    expect(dialog?.getAttribute("aria-modal")).toBe("true");
    expect(dialog?.getAttribute("aria-labelledby")).toBe(
      "forgot-password-title",
    );
    expect(dialog?.querySelector("#forgot-password-title")).not.toBeNull();
    fixture.destroy();
  });
});
