import { Injectable, computed, inject, signal } from '@angular/core';
import { Observable, tap } from 'rxjs';
import {
  AuthResponse,
  LoginRequest,
  RegisterRequest,
  UserSummary,
} from '../models/rideflow.models';
import { RideFlowApiService } from './rideflow-api.service';

const STORAGE_KEY = 'rideflow_jwt_session_v1';

interface StoredSession {
  token: string;
  expiresAt: string;
  user: UserSummary;
}

@Injectable({ providedIn: 'root' })
export class AuthService {
  private readonly api = inject(RideFlowApiService);
  private readonly sessionSignal = signal<StoredSession | null>(this.readStoredSession());

  readonly user = computed(() => this.sessionSignal()?.user ?? null);
  readonly token = computed(() => this.sessionSignal()?.token ?? null);
  readonly isAuthenticated = computed(() => {
    const s = this.sessionSignal();
    if (!s) return false;
    return new Date(s.expiresAt).getTime() > Date.now();
  });
  readonly isDriver = computed(() => this.isAuthenticated() && this.user()?.role === 'Driver');
  readonly isAdmin = computed(() => this.isAuthenticated() && this.user()?.role === 'Admin');

  getToken(): string | null {
    return this.isAuthenticated() ? this.token() : null;
  }

  login(req: LoginRequest): Observable<AuthResponse> {
    return this.api.login(req).pipe(tap((res) => this.persistSession(res)));
  }

  register(req: RegisterRequest): Observable<AuthResponse> {
    return this.api.register(req).pipe(tap((res) => this.persistSession(res)));
  }

  loginDemoRider(): Observable<AuthResponse> {
    return this.login({ email: 'rider@rideflow.in', password: 'Rider@123' });
  }

  loginDemoDriver(): Observable<AuthResponse> {
    return this.login({ email: 'driver@rideflow.in', password: 'Driver@123' });
  }

  loginDemoAdmin(): Observable<AuthResponse> {
    return this.login({ email: 'admin@rideflow.in', password: 'Admin@123' });
  }

  logout(): void {
    this.sessionSignal.set(null);
    try {
      localStorage.removeItem(STORAGE_KEY);
    } catch {}
  }

  private persistSession(res: AuthResponse): void {
    const session: StoredSession = {
      token: res.token,
      expiresAt: res.expiresAt,
      user: res.user,
    };
    this.sessionSignal.set(session);
    try {
      localStorage.setItem(STORAGE_KEY, JSON.stringify(session));
    } catch {}
  }

  private readStoredSession(): StoredSession | null {
    try {
      const raw = localStorage.getItem(STORAGE_KEY);
      if (!raw) return null;
      const parsed = JSON.parse(raw) as StoredSession;
      if (!parsed.token || new Date(parsed.expiresAt).getTime() <= Date.now()) {
        localStorage.removeItem(STORAGE_KEY);
        return null;
      }
      return parsed;
    } catch {
      return null;
    }
  }
}
