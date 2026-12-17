import { Component, OnInit, inject, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { ActivatedRoute, Router } from '@angular/router';
import { HttpErrorResponse } from '@angular/common/http';
import { UserRole } from '../../models/rideflow.models';
import { AuthService } from '../../services/auth.service';
import { RideFlowStateService } from '../../services/rideflow-state.service';

@Component({
  selector: 'app-login-page',
  standalone: true,
  imports: [FormsModule],
  template: `
    <div id="auth-view" class="auth-panel">
      <div class="section-header">
        <h2>{{ authTab() === 'login' ? 'Sign in to RideFlow' : 'Create an account' }}</h2>
        <span class="pill-metric">JWT Auth</span>
      </div>

      @if (requiredRole()) {
        <div id="guard-notice" class="guard-banner" role="status">
          <strong>{{ requiredRole() }} role required</strong>
          <p class="muted-note">
            This page is protected by Angular role guards and ASP.NET Core
            <code>[Authorize(Roles = "{{ requiredRole() }}")]</code>.
            Sign in with a {{ requiredRole() }} account below to continue.
          </p>
        </div>
      }

      <div class="auth-toggle">
        <button
          id="btn-auth-tab-login"
          type="button"
          class="mode-tab"
          [class.active]="authTab() === 'login'"
          (click)="authTab.set('login'); errorMessage.set(null)"
        >
          Sign In
        </button>
        <button
          id="btn-auth-tab-register"
          type="button"
          class="mode-tab"
          [class.active]="authTab() === 'register'"
          (click)="authTab.set('register'); errorMessage.set(null)"
        >
          Register
        </button>
      </div>

      <!-- 1-Click Demo Accounts for all 3 Roles -->
      <div class="demo-accounts">
        <p class="eyebrow">Quick Demo Sign-In (3 Roles)</p>
        <div class="demo-grid">
          <button
            id="btn-demo-rider"
            type="button"
            class="secondary-btn"
            [disabled]="submitting()"
            (click)="signInDemo('Rider')"
          >
            Rider (Priya)
          </button>
          <button
            id="btn-demo-driver"
            type="button"
            class="secondary-btn"
            [disabled]="submitting()"
            (click)="signInDemo('Driver')"
          >
            Driver (Arjun)
          </button>
          <button
            id="btn-demo-admin"
            type="button"
            class="primary-btn compact-btn"
            [disabled]="submitting()"
            (click)="signInDemo('Admin')"
          >
            Admin (Vikram)
          </button>
        </div>
      </div>

      @if (errorMessage()) {
        <p id="auth-error" class="inline-error" role="alert">{{ errorMessage() }}</p>
      }

      @if (authTab() === 'login') {
        <form class="auth-form" (ngSubmit)="submitLogin()">
          <div class="form-group">
            <label for="login-email">Email</label>
            <input
              id="login-email"
              name="email"
              type="email"
              required
              placeholder="rider@rideflow.in / driver@rideflow.in / admin@rideflow.in"
              [(ngModel)]="email"
            />
          </div>
          <div class="form-group">
            <label for="login-password">Password</label>
            <input
              id="login-password"
              name="password"
              type="password"
              required
              placeholder="Enter password"
              [(ngModel)]="password"
            />
          </div>
          <button id="btn-login-submit" type="submit" class="primary-btn" [disabled]="submitting()">
            {{ submitting() ? 'Signing in...' : 'Sign In' }}
          </button>
        </form>
      } @else {
        <form class="auth-form" (ngSubmit)="submitRegister()">
          <div class="form-group">
            <label for="reg-name">Full Name</label>
            <input
              id="reg-name"
              name="fullName"
              type="text"
              required
              placeholder="Aarav Mehta"
              [(ngModel)]="fullName"
            />
          </div>
          <div class="form-group">
            <label for="reg-email">Email</label>
            <input
              id="reg-email"
              name="regEmail"
              type="email"
              required
              placeholder="you@example.com"
              [(ngModel)]="email"
            />
          </div>
          <div class="form-group">
            <label for="reg-password">Password (min 6 chars)</label>
            <input
              id="reg-password"
              name="regPassword"
              type="password"
              required
              minlength="6"
              placeholder="Create a password"
              [(ngModel)]="password"
            />
          </div>
          <div class="form-group">
            <label for="reg-role">Account Role</label>
            <select id="reg-role" name="role" [(ngModel)]="role">
              <option value="Rider">Rider (Book trips)</option>
              <option value="Driver">Driver Partner (Accept rides &amp; earn)</option>
            </select>
          </div>

          @if (role === 'Driver') {
            <div class="form-group">
              <label for="reg-vehicle">Vehicle Model</label>
              <input
                id="reg-vehicle"
                name="vehicle"
                type="text"
                placeholder="Maruti Suzuki Dzire"
                [(ngModel)]="vehicle"
              />
            </div>
            <div class="form-group">
              <label for="reg-plate">License Plate</label>
              <input
                id="reg-plate"
                name="plate"
                type="text"
                placeholder="KA-01-RF-2026"
                [(ngModel)]="plate"
              />
            </div>
          }

          <button id="btn-register-submit" type="submit" class="primary-btn" [disabled]="submitting()">
            {{ submitting() ? 'Creating account...' : 'Create ' + role + ' Account' }}
          </button>
        </form>
      }
    </div>
  `,
})
export class LoginPageComponent implements OnInit {
  private readonly auth = inject(AuthService);
  private readonly state = inject(RideFlowStateService);
  private readonly route = inject(ActivatedRoute);
  private readonly router = inject(Router);

  readonly authTab = signal<'login' | 'register'>('login');
  readonly requiredRole = signal<string | null>(null);
  readonly submitting = signal<boolean>(false);
  readonly errorMessage = signal<string | null>(null);

  fullName = '';
  email = '';
  password = '';
  role: UserRole = 'Rider';
  vehicle = 'Maruti Suzuki Dzire';
  plate = 'KA-01-RF-2026';

  private returnUrl = '/rider';

  ngOnInit(): void {
    this.route.queryParamMap.subscribe((params) => {
      this.returnUrl = params.get('returnUrl') || '/rider';
      const reqRole = params.get('requiredRole');
      this.requiredRole.set(reqRole);
      if (reqRole === 'Driver') {
        this.role = 'Driver';
      }
    });
  }

  signInDemo(targetRole: UserRole): void {
    this.submitting.set(true);
    this.errorMessage.set(null);
    const req$ =
      targetRole === 'Admin'
        ? this.auth.loginDemoAdmin()
        : targetRole === 'Driver'
          ? this.auth.loginDemoDriver()
          : this.auth.loginDemoRider();

    req$.subscribe({
      next: (res) => this.handleSuccess(res.user.fullName, res.user.role),
      error: (err: HttpErrorResponse) => this.handleError(err),
    });
  }

  submitLogin(): void {
    this.submitting.set(true);
    this.errorMessage.set(null);
    this.auth.login({ email: this.email, password: this.password }).subscribe({
      next: (res) => this.handleSuccess(res.user.fullName, res.user.role),
      error: (err: HttpErrorResponse) => this.handleError(err),
    });
  }

  submitRegister(): void {
    this.submitting.set(true);
    this.errorMessage.set(null);
    this.auth
      .register({
        fullName: this.fullName,
        email: this.email,
        password: this.password,
        role: this.role,
        vehicle: this.role === 'Driver' ? this.vehicle : undefined,
        plate: this.role === 'Driver' ? this.plate : undefined,
      })
      .subscribe({
        next: (res) => this.handleSuccess(res.user.fullName, res.user.role),
        error: (err: HttpErrorResponse) => this.handleError(err),
      });
  }

  private handleSuccess(name: string, role: UserRole): void {
    this.submitting.set(false);
    this.state.onAuthChanged();
    this.state.showToast(`Signed in as ${name} (${role})`);
    let destination = this.returnUrl;
    if (destination === '/driver' && role !== 'Driver') destination = '/rider';
    if (destination === '/admin' && role !== 'Admin') destination = '/rider';
    if (destination === '/rider' && role === 'Admin') destination = '/admin';
    this.router.navigateByUrl(destination);
  }

  private handleError(err: HttpErrorResponse): void {
    this.submitting.set(false);
    this.errorMessage.set(err.error?.error ?? 'Authentication failed. Check your credentials.');
  }
}
