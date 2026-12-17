import { Component, EventEmitter, Input, Output } from '@angular/core';
import { FormsModule } from '@angular/forms';
import {
  FareEstimateResponse,
  Landmark,
  PickTarget,
  PlaceSearchResult,
  Ride,
  TierEstimate,
} from '../../models/rideflow.models';

@Component({
  selector: 'app-rider-panel',
  standalone: true,
  imports: [FormsModule],
  template: `
    @if (!activeRide) {
      <div id="rider-booking-flow">
        <div class="section-header">
          <h2>Where to?</h2>
          <span id="route-summary-badge" class="pill-metric">
            @if (estimate && selectedTierEstimate) {
              {{ estimate.route.distanceKm }} km · {{ selectedTierEstimate.durationMin }} min
            } @else {
              Select route
            }
          </span>
        </div>

        <div class="route-card">
          <div class="route-field">
            <span class="pin-indicator pickup" aria-hidden="true"></span>
            <div class="field-body">
              <label for="select-pickup">Pickup location</label>
              <select
                id="select-pickup"
                [ngModel]="pickupId"
                (ngModelChange)="pickupChange.emit($event)"
              >
                @if (customPickup) {
                  <option [value]="customPickup.id">Pin: {{ customPickup.name }}</option>
                }
                @for (lm of landmarks; track lm.id) {
                  <option [value]="lm.id">{{ lm.name }} ({{ lm.area }})</option>
                }
              </select>
            </div>
            <button
              id="btn-map-pickup"
              type="button"
              class="mini-btn"
              (click)="startMapPick.emit('pickup')"
            >
              Map
            </button>
          </div>

          <div class="route-divider">
            <button
              id="btn-swap-route"
              type="button"
              class="swap-btn"
              aria-label="Swap pickup and drop-off"
              (click)="swapRoute.emit()"
            >
              ⇅
            </button>
          </div>

          <div class="route-field">
            <span class="pin-indicator dropoff" aria-hidden="true"></span>
            <div class="field-body">
              <label for="select-dropoff">Drop-off destination</label>
              <select
                id="select-dropoff"
                [ngModel]="dropoffId"
                (ngModelChange)="dropoffChange.emit($event)"
              >
                @if (customDropoff) {
                  <option [value]="customDropoff.id">Pin: {{ customDropoff.name }}</option>
                }
                @for (lm of landmarks; track lm.id) {
                  <option [value]="lm.id">{{ lm.name }} ({{ lm.area }})</option>
                }
              </select>
            </div>
            <button
              id="btn-map-dropoff"
              type="button"
              class="mini-btn"
              (click)="startMapPick.emit('dropoff')"
            >
              Map
            </button>
          </div>
        </div>

        <div class="quick-places" aria-label="Quick destination presets">
          <button type="button" class="quick-chip" (click)="applyPreset.emit({ pickupId: 'tuni_railway', dropoffId: 'payakaraopeta' })">
            Tuni Stn → Payakaraopeta
          </button>
          <button type="button" class="quick-chip" (click)="applyPreset.emit({ pickupId: 'tuni_bus_stand', dropoffId: 'annavaram' })">
            Tuni Bus Stand → Annavaram
          </button>
          <button type="button" class="quick-chip" (click)="applyPreset.emit({ pickupId: 'tuni_bypass', dropoffId: 'talupulamma_lova' })">
            Tuni Bypass → Talupulamma Lova
          </button>
        </div>

        @if (routeError) {
          <p id="route-error" class="inline-error" role="alert">{{ routeError }}</p>
        }

        <div class="section-header compact">
          <h3>Choose a ride</h3>
          <span class="muted-note">Tap a ride tier</span>
        </div>

        <div id="tier-list" class="tier-list" role="radiogroup" aria-label="Vehicle options">
          @for (tier of estimate?.estimates ?? []; track tier.tierId) {
            <button
              type="button"
              class="tier-card"
              [class.selected]="tier.tierId === selectedTierId"
              [attr.aria-checked]="tier.tierId === selectedTierId"
              role="radio"
              (click)="tierSelect.emit(tier.tierId)"
            >
              <div class="tier-left">
                <span class="tier-badge-icon">{{ tier.code }}</span>
                <div>
                  <div class="tier-name-row">
                    <span class="tier-name">{{ tier.name }}</span>
                    <span class="tier-tag">{{ tier.badge }}</span>
                  </div>
                  <div class="tier-sub">{{ tier.subtitle }} · {{ tier.seats }} seat{{ tier.seats > 1 ? 's' : '' }}</div>
                </div>
              </div>
              <div class="tier-price">
                <span class="tier-fare">
                  @if (tier.discount > 0) {
                    <span class="tier-strike">₹{{ tier.rawFare }}</span>
                  }
                  ₹{{ tier.finalFare }}
                </span>
                <span class="tier-eta">{{ tier.pickupEtaMin }} min away</span>
              </div>
            </button>
          }
        </div>

        <div class="checkout-row">
          <div class="promo-box">
            <input
              id="input-promo"
              type="text"
              maxlength="20"
              placeholder="Promo: WELCOME20 or RIDE50"
              [(ngModel)]="promoInput"
              (keyup.enter)="applyPromo.emit(promoInput)"
            />
            <button id="btn-apply-promo" type="button" class="secondary-btn" (click)="applyPromo.emit(promoInput)">
              Apply
            </button>
          </div>
          <div class="payment-box">
            <label for="select-payment">Pay with</label>
            <select
              id="select-payment"
              [ngModel]="paymentMethod"
              (ngModelChange)="paymentChange.emit($event)"
            >
              <option value="UPI">UPI (Instant)</option>
              <option value="Cash">Cash</option>
              <option value="Wallet">RideFlow Wallet</option>
              <option value="Card">Debit / Credit Card</option>
            </select>
          </div>
        </div>

        @if (estimate?.promoMessage) {
          <p
            id="promo-feedback"
            class="promo-feedback"
            [class.error-text]="!estimate?.promoValid"
          >
            {{ estimate?.promoMessage }}
          </p>
        }

        <button
          id="btn-book-ride"
          type="button"
          class="primary-btn"
          [disabled]="!selectedTierEstimate || !!routeError || busy"
          (click)="bookRide.emit()"
        >
          @if (selectedTierEstimate) {
            Request {{ selectedTierEstimate.name }} · ₹{{ selectedTierEstimate.finalFare }}
          } @else {
            Select valid route
          }
        </button>
      </div>
    } @else {
      <div id="rider-active-trip">
        <div class="trip-status-banner">
          <div>
            <p class="eyebrow highlight">{{ stageMeta.eyebrow }}</p>
            <h2>{{ stageMeta.headline }}</h2>
          </div>
          <span class="eta-badge">{{ stageMeta.eta }}</span>
        </div>

        <div class="progress-track" aria-label="Trip progress">
          <div class="progress-fill" [style.width.%]="progressPercent"></div>
        </div>

        @if (activeRide.status !== 'searching') {
          <div class="driver-card">
            <div class="driver-avatar">{{ driverInitials }}</div>
            <div class="driver-meta">
              <div class="driver-top">
                <strong>{{ activeRide.driverName }}</strong>
                <span class="rating-pill">★ {{ activeRide.driverRating }}</span>
              </div>
              <p class="muted-note">{{ activeRide.driverVehicle }} · {{ activeRide.driverPlate }}</p>
            </div>
            <div class="otp-box" aria-label="Ride verification PIN">
              <span class="otp-label">PIN</span>
              <strong>{{ activeRide.otp }}</strong>
            </div>
          </div>
        }

        <div class="trip-route-summary">
          <div class="summary-stop">
            <span class="pin-indicator pickup"></span>
            <div>
              <span class="stop-label">Pickup</span>
              <strong>{{ activeRide.pickupName }}</strong>
            </div>
          </div>
          <div class="summary-stop">
            <span class="pin-indicator dropoff"></span>
            <div>
              <span class="stop-label">Drop-off</span>
              <strong>{{ activeRide.dropoffName }}</strong>
            </div>
          </div>
        </div>

        <div class="fare-strip">
          <div>
            <span class="muted-note">{{ activeRide.paymentMethod }} · {{ activeRide.tierName }}</span>
            <strong>₹{{ activeRide.fare }}</strong>
          </div>
          <div class="safety-actions">
            <button type="button" class="secondary-btn" (click)="shareEta.emit()">Share ETA</button>
            <button type="button" class="danger-ghost-btn" (click)="sosAlert.emit()">SOS</button>
          </div>
        </div>

        <div class="trip-controls">
          <button id="btn-advance-stage" type="button" class="primary-btn" (click)="advanceStage.emit()">
            {{ stageMeta.nextLabel }}
          </button>
          <button id="btn-open-driver-view" type="button" class="secondary-btn" (click)="openDriverMode.emit()">
            Control in Driver Mode
          </button>
          @if (activeRide.status !== 'in_trip') {
            <button id="btn-cancel-ride" type="button" class="danger-ghost-btn full" (click)="cancelRide.emit()">
              Cancel Ride
            </button>
          }
        </div>
      </div>
    }
  `,
})
export class RiderPanelComponent {
  @Input() landmarks: Landmark[] = [];
  @Input() pickupId = 'tuni_railway';
  @Input() dropoffId = 'payakaraopeta';
  @Input() customPickup: PlaceSearchResult | null = null;
  @Input() customDropoff: PlaceSearchResult | null = null;
  @Input() selectedTierId = 'go';
  @Input() paymentMethod = 'UPI';
  @Input() estimate: FareEstimateResponse | null = null;
  @Input() routeError: string | null = null;
  @Input() activeRide: Ride | null = null;
  @Input() progressPercent = 15;
  @Input() busy = false;

  @Output() pickupChange = new EventEmitter<string>();
  @Output() dropoffChange = new EventEmitter<string>();
  @Output() swapRoute = new EventEmitter<void>();
  @Output() startMapPick = new EventEmitter<PickTarget>();
  @Output() applyPreset = new EventEmitter<{ pickupId: string; dropoffId: string }>();
  @Output() tierSelect = new EventEmitter<string>();
  @Output() applyPromo = new EventEmitter<string>();
  @Output() paymentChange = new EventEmitter<string>();
  @Output() bookRide = new EventEmitter<void>();
  @Output() advanceStage = new EventEmitter<void>();
  @Output() openDriverMode = new EventEmitter<void>();
  @Output() cancelRide = new EventEmitter<void>();
  @Output() shareEta = new EventEmitter<void>();
  @Output() sosAlert = new EventEmitter<void>();

  promoInput = '';

  get selectedTierEstimate(): TierEstimate | undefined {
    return (
      this.estimate?.estimates.find((e) => e.tierId === this.selectedTierId) ??
      this.estimate?.estimates[2]
    );
  }

  get driverInitials(): string {
    if (!this.activeRide) return 'RF';
    return this.activeRide.driverName
      .split(' ')
      .map((part) => part[0])
      .join('')
      .slice(0, 2)
      .toUpperCase();
  }

  get stageMeta(): { eyebrow: string; headline: string; eta: string; nextLabel: string } {
    const ride = this.activeRide;
    if (!ride) return { eyebrow: '', headline: '', eta: '', nextLabel: '' };
    switch (ride.status) {
      case 'searching':
        return {
          eyebrow: 'Dispatching',
          headline: 'Connecting to nearby driver...',
          eta: 'Finding',
          nextLabel: 'Assign Driver Now',
        };
      case 'enroute_pickup':
        return {
          eyebrow: 'Driver En Route',
          headline: `${ride.driverName} is heading to pickup`,
          eta: '3 min',
          nextLabel: 'Mark Driver Arrived',
        };
      case 'arrived':
        return {
          eyebrow: 'Driver Waiting at Pickup',
          headline: `Share PIN ${ride.otp} to begin`,
          eta: 'Arrived',
          nextLabel: 'Verify PIN & Start Trip',
        };
      default:
        return {
          eyebrow: 'On Trip',
          headline: `Heading to ${ride.dropoffName}`,
          eta: `${ride.durationMin} min`,
          nextLabel: 'Complete Trip Now',
        };
    }
  }
}
