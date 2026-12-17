import { Injectable, OnDestroy, inject, signal } from '@angular/core';
import { HttpErrorResponse } from '@angular/common/http';
import { Router } from '@angular/router';
import { Subscription } from 'rxjs';
import {
  ActiveCarPosition,
  CityDataResponse,
  CreateRideResponse,
  DriverProfile,
  FareEstimateResponse,
  MapPoint,
  PickTarget,
  Ride,
  RouteResult,
} from '../models/rideflow.models';
import { RideFlowApiService } from './rideflow-api.service';
import { AuthService } from './auth.service';
import { RideRealtimeService } from './ride-realtime.service';

@Injectable({ providedIn: 'root' })
export class RideFlowStateService implements OnDestroy {
  private readonly api = inject(RideFlowApiService);
  private readonly auth = inject(AuthService);
  private readonly realtime = inject(RideRealtimeService);
  private readonly router = inject(Router);

  readonly theme = signal<'light' | 'dark'>('light');
  readonly surge = signal<number>(1.0);
  readonly pickupId = signal<string>('indiranagar');
  readonly dropoffId = signal<string>('koramangala');
  readonly selectedTierId = signal<string>('go');
  readonly paymentMethod = signal<string>('UPI');
  readonly promoCode = signal<string>('');
  readonly pickTarget = signal<PickTarget>(null);

  readonly cityData = signal<CityDataResponse | null>(null);
  readonly estimate = signal<FareEstimateResponse | null>(null);
  readonly routeError = signal<string | null>(null);
  readonly driverProfile = signal<DriverProfile | null>(null);
  readonly rides = signal<Ride[]>([]);

  readonly activeRide = signal<Ride | null>(null);
  readonly activeRoute = signal<RouteResult | null>(null);
  readonly approachRoute = signal<RouteResult | null>(null);
  readonly activeCar = signal<ActiveCarPosition | null>(null);
  readonly tripProgressPercent = signal<number>(15);
  readonly pendingReceipt = signal<Ride | null>(null);
  readonly otpError = signal<string | null>(null);
  readonly busy = signal<boolean>(false);
  readonly toastMessage = signal<string | null>(null);

  private initialized = false;
  private phaseTimer: ReturnType<typeof setInterval> | ReturnType<typeof setTimeout> | null = null;
  private toastTimer: ReturnType<typeof setTimeout> | null = null;
  private readonly subs = new Subscription();

  init(): void {
    if (this.initialized) return;
    this.initialized = true;

    this.api.getCityData().subscribe({
      next: (data) => {
        this.cityData.set(data);
        this.refreshEstimate();
      },
      error: () => this.showToast('Unable to reach RideFlow .NET API'),
    });

    this.subs.add(
      this.realtime.rideCreated$.subscribe((payload) => {
        this.hydrateActiveRide(payload);
        this.refreshRides();
      })
    );

    this.subs.add(
      this.realtime.rideUpdated$.subscribe((res) => {
        if (this.auth.isDriver()) {
          this.driverProfile.set(res.driverProfile);
        }
        const current = this.activeRide();
        if (current && current.id === res.ride.id) {
          if (res.ride.status === 'completed') {
            this.handleTripCompleted(res.ride);
          } else if (res.ride.status === 'cancelled') {
            this.clearActiveRideState();
            this.refreshRides();
            this.refreshEstimate();
          } else if (current.status !== res.ride.status) {
            this.activeRide.set(res.ride);
            this.startPhaseAnimation();
          }
        }
        this.refreshRides();
      })
    );

    this.subs.add(
      this.realtime.driverProfileUpdated$.subscribe((profile) => {
        if (this.auth.isDriver()) {
          this.driverProfile.set(profile);
        }
      })
    );

    this.realtime.start();
    this.syncAuthenticatedData();
  }

  syncAuthenticatedData(): void {
    if (!this.auth.isAuthenticated()) {
      this.rides.set([]);
      this.driverProfile.set(null);
      return;
    }

    this.refreshRides();

    this.api.getActiveRide().subscribe({
      next: (res) => {
        if (res?.ride) {
          this.hydrateActiveRide(res);
        }
      },
    });

    if (this.auth.isDriver()) {
      this.api.getDriverProfile().subscribe({
        next: (profile) => this.driverProfile.set(profile),
      });
    } else {
      this.driverProfile.set(null);
    }
  }

  onAuthChanged(): void {
    this.realtime.restart();
    this.syncAuthenticatedData();
  }

  ngOnDestroy(): void {
    this.clearPhaseTimer();
    if (this.toastTimer) clearTimeout(this.toastTimer);
    this.subs.unsubscribe();
  }

  get displayedRoutePoints(): MapPoint[] {
    if (this.activeRoute()) return this.activeRoute()!.points;
    return this.estimate()?.route.points ?? [];
  }

  get displayedApproachPoints(): MapPoint[] {
    const ride = this.activeRide();
    if (ride?.status === 'enroute_pickup' && this.approachRoute()) {
      return this.approachRoute()!.points;
    }
    return [];
  }

  toggleTheme(): void {
    const next = this.theme() === 'dark' ? 'light' : 'dark';
    this.theme.set(next);
    document.documentElement.setAttribute('data-theme', next);
  }

  toggleSurge(): void {
    const next = this.surge() === 1.0 ? 1.35 : 1.0;
    this.surge.set(next);
    this.refreshEstimate();
    this.showToast(next > 1 ? 'Peak traffic demand pricing (1.35×) enabled' : 'Standard pricing restored');
  }

  setPickup(id: string): void {
    this.pickupId.set(id);
    this.refreshEstimate();
  }

  setDropoff(id: string): void {
    this.dropoffId.set(id);
    this.refreshEstimate();
  }

  swapRoute(): void {
    const prevPickup = this.pickupId();
    this.pickupId.set(this.dropoffId());
    this.dropoffId.set(prevPickup);
    this.refreshEstimate();
  }

  applyPreset(preset: { pickupId: string; dropoffId: string }): void {
    this.pickupId.set(preset.pickupId);
    this.dropoffId.set(preset.dropoffId);
    this.refreshEstimate();
  }

  applyPromo(code: string): void {
    this.promoCode.set(code.trim().toUpperCase());
    this.refreshEstimate();
  }

  onMapLandmarkClicked(landmarkId: string): void {
    if (this.activeRide()) return;
    const target = this.pickTarget();
    if (target === 'pickup') {
      this.pickupId.set(landmarkId);
      this.pickTarget.set(null);
    } else if (target === 'dropoff') {
      this.dropoffId.set(landmarkId);
      this.pickTarget.set(null);
    } else if (landmarkId !== this.pickupId()) {
      this.dropoffId.set(landmarkId);
    }
    this.refreshEstimate();
  }

  refreshEstimate(): void {
    if (this.pickupId() === this.dropoffId()) {
      this.routeError.set('Choose two different locations for pickup and drop-off.');
      this.estimate.set(null);
      return;
    }

    this.api
      .estimateFares({
        pickupId: this.pickupId(),
        dropoffId: this.dropoffId(),
        surge: this.surge(),
        promoCode: this.promoCode() || null,
      })
      .subscribe({
        next: (res) => {
          this.routeError.set(null);
          this.estimate.set(res);
        },
        error: (err: HttpErrorResponse) => {
          this.routeError.set(err.error?.error ?? 'Unable to calculate route estimate.');
          this.estimate.set(null);
        },
      });
  }

  refreshRides(): void {
    if (!this.auth.isAuthenticated()) return;
    this.api.getRides().subscribe({
      next: (list) => this.rides.set(list),
    });
  }

  bookRide(driverInitiated = false, custom?: { pickupId: string; dropoffId: string; tierId: string }): void {
    if (!this.auth.isAuthenticated()) {
      this.showToast('Sign in to request a ride');
      this.router.navigate(['/login'], { queryParams: { returnUrl: '/rider' } });
      return;
    }

    const pickupId = custom?.pickupId ?? this.pickupId();
    const dropoffId = custom?.dropoffId ?? this.dropoffId();
    const tierId = custom?.tierId ?? this.selectedTierId();
    if (pickupId === dropoffId) {
      this.showToast('Pickup and drop-off must be different');
      return;
    }

    this.busy.set(true);
    this.api
      .createRide({
        pickupId,
        dropoffId,
        tierId,
        paymentMethod: this.paymentMethod(),
        surge: this.surge(),
        promoCode: driverInitiated ? null : this.promoCode() || null,
        driverControlled: driverInitiated,
      })
      .subscribe({
        next: (res) => {
          this.busy.set(false);
          this.hydrateActiveRide(res);
          this.refreshRides();
          this.showToast(
            driverInitiated ? 'New passenger request received!' : 'Searching for nearby drivers...'
          );
        },
        error: (err: HttpErrorResponse) => {
          this.busy.set(false);
          this.showToast(err.error?.error ?? 'Failed to create ride.');
        },
      });
  }

  advanceTripStage(fromDriver: boolean): void {
    const ride = this.activeRide();
    if (!ride) return;

    const nextMap: Record<string, Ride['status']> = {
      searching: 'enroute_pickup',
      enroute_pickup: 'arrived',
      arrived: 'in_trip',
      in_trip: 'completed',
    };
    const nextStatus = nextMap[ride.status];
    if (!nextStatus) return;

    this.clearPhaseTimer();
    this.api.updateRideStatus(ride.id, nextStatus, fromDriver).subscribe({
      next: (res) => {
        if (this.auth.isDriver()) {
          this.driverProfile.set(res.driverProfile);
        }
        if (res.ride.status === 'completed') {
          this.handleTripCompleted(res.ride);
          return;
        }
        this.activeRide.set(res.ride);
        this.startPhaseAnimation();

        if (res.ride.status === 'enroute_pickup') {
          this.showToast(`${res.ride.driverName} is heading to pickup!`);
        } else if (res.ride.status === 'arrived') {
          this.showToast(`Driver arrived! Share PIN ${res.ride.otp} to begin.`);
        } else if (res.ride.status === 'in_trip') {
          this.showToast('PIN verified — heading to your destination!');
        }
      },
      error: (err: HttpErrorResponse) => {
        this.showToast(err.error?.error ?? 'Could not update ride status.');
      },
    });
  }

  verifyOtp(otp: string): void {
    const ride = this.activeRide();
    if (!ride) return;

    this.api.verifyOtp(ride.id, otp).subscribe({
      next: (res) => {
        this.otpError.set(null);
        this.driverProfile.set(res.driverProfile);
        this.activeRide.set(res.ride);
        this.startPhaseAnimation();
        this.showToast('PIN verified — trip started!');
      },
      error: (err: HttpErrorResponse) => {
        this.otpError.set(err.error?.error ?? 'Invalid 4-digit PIN.');
      },
    });
  }

  cancelActiveRide(silentMessage?: string): void {
    const ride = this.activeRide();
    if (!ride) return;

    this.clearPhaseTimer();
    this.api.updateRideStatus(ride.id, 'cancelled', false).subscribe({
      next: (res) => {
        if (this.auth.isDriver()) {
          this.driverProfile.set(res.driverProfile);
        }
        this.clearActiveRideState();
        this.refreshRides();
        this.refreshEstimate();
        this.showToast(silentMessage ?? 'Ride cancelled');
      },
    });
  }

  toggleDriverOnline(): void {
    const current = this.driverProfile();
    if (!current) return;
    this.api.updateDriverStatus(!current.online).subscribe({
      next: (updated) => {
        this.driverProfile.set(updated);
        this.showToast(updated.online ? 'You are now Online' : 'You are now Offline');
      },
    });
  }

  simulateIncomingRequest(): void {
    if (!this.driverProfile()?.online) return;
    const sample: Array<{ pickupId: string; dropoffId: string; tierId: string }> = [
      { pickupId: 'mg_road', dropoffId: 'indiranagar', tierId: 'premier' },
      { pickupId: 'koramangala', dropoffId: 'bellandur', tierId: 'go' },
      { pickupId: 'hsr', dropoffId: 'ecity', tierId: 'go' },
      { pickupId: 'jayanagar', dropoffId: 'cubbon', tierId: 'auto' },
    ];
    const picked = sample[Math.floor(Math.random() * sample.length)];
    this.bookRide(true, picked);
  }

  submitReceipt(payload: { rideId: string; rating: number; tip: number }): void {
    this.api.rateRide(payload.rideId, payload.rating, payload.tip).subscribe({
      next: (res) => {
        if (this.auth.isDriver()) {
          this.driverProfile.set(res.driverProfile);
        }
        this.pendingReceipt.set(null);
        this.refreshRides();
        this.showToast('Thanks for riding with RideFlow!');
      },
    });
  }

  rebookRide(ride: Ride): void {
    this.pickupId.set(ride.pickupId);
    this.dropoffId.set(ride.dropoffId);
    this.selectedTierId.set(ride.tierId || 'go');
    this.refreshEstimate();
    this.router.navigate(['/rider']);
    this.showToast('Route loaded — ready to book!');
  }

  showToast(message: string): void {
    this.toastMessage.set(message);
    if (this.toastTimer) clearTimeout(this.toastTimer);
    this.toastTimer = setTimeout(() => this.toastMessage.set(null), 2800);
  }

  private hydrateActiveRide(res: CreateRideResponse): void {
    const existing = this.activeRide();
    this.pickupId.set(res.ride.pickupId);
    this.dropoffId.set(res.ride.dropoffId);
    this.activeRide.set(res.ride);
    this.activeRoute.set(res.route);
    this.approachRoute.set(res.approachRoute);
    this.otpError.set(null);
    if (!existing || existing.id !== res.ride.id || existing.status !== res.ride.status) {
      this.startPhaseAnimation();
    }
  }

  private handleTripCompleted(completedRide: Ride): void {
    this.clearActiveRideState();
    this.pendingReceipt.set(completedRide);
    this.refreshRides();
    this.refreshEstimate();
  }

  private clearActiveRideState(): void {
    this.clearPhaseTimer();
    this.activeRide.set(null);
    this.activeRoute.set(null);
    this.approachRoute.set(null);
    this.activeCar.set(null);
  }

  private clearPhaseTimer(): void {
    if (this.phaseTimer !== null) {
      clearInterval(this.phaseTimer);
      clearTimeout(this.phaseTimer);
      this.phaseTimer = null;
    }
  }

  private startPhaseAnimation(): void {
    this.clearPhaseTimer();
    const ride = this.activeRide();
    if (!ride) return;

    if (ride.status === 'searching') {
      this.tripProgressPercent.set(14);
      this.activeCar.set(null);
      if (!ride.driverControlled) {
        this.phaseTimer = setTimeout(() => {
          if (this.activeRide()?.status === 'searching') {
            this.advanceTripStage(false);
          }
        }, 2400);
      }
      return;
    }

    if (ride.status === 'enroute_pickup') {
      this.tripProgressPercent.set(35);
      const pts = this.approachRoute()?.points ?? this.activeRoute()?.points ?? [];
      let progress = 0;
      this.phaseTimer = setInterval(() => {
        if (this.activeRide()?.status !== 'enroute_pickup') {
          this.clearPhaseTimer();
          return;
        }
        progress = Math.min(1, progress + 0.028);
        this.activeCar.set(this.interpolatePolyline(pts, progress));
        if (progress >= 1) {
          this.clearPhaseTimer();
          if (!this.activeRide()?.driverControlled) {
            this.advanceTripStage(false);
          }
        }
      }, 120);
      return;
    }

    if (ride.status === 'arrived') {
      this.tripProgressPercent.set(52);
      const pickup = this.cityData()?.landmarks.find((l) => l.id === ride.pickupId);
      if (pickup) {
        this.activeCar.set({ x: pickup.x, y: pickup.y, angle: 0 });
      }
      return;
    }

    if (ride.status === 'in_trip') {
      const pts = this.activeRoute()?.points ?? [];
      let progress = 0;
      this.tripProgressPercent.set(56);
      this.phaseTimer = setInterval(() => {
        if (this.activeRide()?.status !== 'in_trip') {
          this.clearPhaseTimer();
          return;
        }
        progress = Math.min(1, progress + 0.022);
        this.activeCar.set(this.interpolatePolyline(pts, progress));
        this.tripProgressPercent.set(Math.round(56 + progress * 44));
        if (progress >= 1) {
          this.clearPhaseTimer();
          this.advanceTripStage(this.activeRide()?.driverControlled ?? false);
        }
      }, 120);
    }
  }

  private interpolatePolyline(points: MapPoint[], progress: number): ActiveCarPosition {
    if (!points.length) return { x: 455, y: 285, angle: 0 };
    if (points.length === 1) return { x: points[0].x, y: points[0].y, angle: 0 };

    const clamped = Math.max(0, Math.min(1, progress));
    const lengths: number[] = [];
    let total = 0;
    for (let i = 0; i < points.length - 1; i++) {
      const len = Math.hypot(points[i + 1].x - points[i].x, points[i + 1].y - points[i].y);
      lengths.push(len);
      total += len;
    }
    if (total === 0) return { x: points[0].x, y: points[0].y, angle: 0 };

    let target = clamped * total;
    for (let i = 0; i < lengths.length; i++) {
      if (target <= lengths[i] || i === lengths.length - 1) {
        const localT = lengths[i] === 0 ? 0 : target / lengths[i];
        const p0 = points[i];
        const p1 = points[i + 1];
        return {
          x: p0.x + (p1.x - p0.x) * localT,
          y: p0.y + (p1.y - p0.y) * localT,
          angle: Math.atan2(p1.y - p0.y, p1.x - p0.x),
        };
      }
      target -= lengths[i];
    }
    const last = points[points.length - 1];
    return { x: last.x, y: last.y, angle: 0 };
  }
}
