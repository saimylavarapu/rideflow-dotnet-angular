import { Component, EventEmitter, Input, Output } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { RouterLink } from '@angular/router';
import { DriverProfile, Ride } from '../../models/rideflow.models';

@Component({
  selector: 'app-driver-panel',
  standalone: true,
  imports: [FormsModule, RouterLink],
  template: `
    @if (profile) {
      <div class="driver-header-card">
        <div>
          <p class="eyebrow">
            Partner Console ·
            <span [class.error-text]="profile.accountStatus === 'Suspended'">{{ profile.accountStatus }}</span>
          </p>
          <h2>{{ profile.name }}</h2>
          <p class="muted-note">{{ profile.vehicle }} · {{ profile.plate }}</p>
        </div>
        <button
          id="btn-driver-online"
          type="button"
          class="online-toggle"
          [class.online]="profile.online"
          [class.offline]="!profile.online"
          (click)="toggleOnline.emit()"
        >
          {{ profile.online ? 'Online' : 'Offline' }}
        </button>
      </div>

      @if (profile.accountStatus === 'Suspended') {
        <p class="inline-error" role="alert">
          Account suspended by Admin. Contact support or ask Admin to re-approve your profile.
        </p>
      }

      <div class="metrics-row">
        <div class="metric-box">
          <span class="metric-label">Wallet Balance</span>
          <strong id="driver-wallet" [class.error-text]="profile.walletBalance < 0">
            ₹{{ profile.walletBalance.toLocaleString('en-IN') }}
          </strong>
        </div>
        <div class="metric-box">
          <span class="metric-label">Today's Trips</span>
          <strong id="driver-trips-count">{{ profile.tripsToday }}</strong>
        </div>
        <div class="metric-box">
          <span class="metric-label">Rating</span>
          <strong>{{ profile.rating }} ★</strong>
        </div>
      </div>

      <div class="wallet-link-strip">
        <span class="muted-note">UPI: <strong>{{ profile.upiId }}</strong></span>
        <a routerLink="/payments" class="mini-btn link-btn">Payout Ledger →</a>
      </div>

      @if (!activeRide) {
        <div class="partner-card">
          <h3>Ready for ride requests</h3>
          <p class="muted-note">
            Book a ride from the Rider tab or trigger a live passenger request below. Online fares credit your share to Wallet; Cash fares debit platform commission.
          </p>
          <button
            id="btn-simulate-request"
            type="button"
            class="primary-btn"
            [disabled]="!profile.online"
            (click)="simulateRequest.emit()"
          >
            {{ profile.online ? 'Simulate Incoming Request' : 'Go Online to Receive Requests' }}
          </button>
        </div>
      } @else if (activeRide.status === 'searching') {
        <div class="partner-card">
          <div class="section-header compact">
            <span class="eyebrow highlight">Incoming Ride Offer</span>
            <strong class="payout-value">Fare ₹{{ activeRide.fare }}</strong>
          </div>
          <h3>{{ activeRide.pickupName }} → {{ activeRide.dropoffName }}</h3>
          <p class="muted-note">
            {{ activeRide.distanceKm }} km · {{ activeRide.durationMin }} min · {{ activeRide.tierName }} · {{ activeRide.paymentMethod }}
          </p>
          <div class="button-pair">
            <button id="btn-driver-decline" type="button" class="secondary-btn" (click)="declineRide.emit()">
              Decline
            </button>
            <button id="btn-driver-accept" type="button" class="primary-btn" (click)="acceptRide.emit()">
              Accept Ride
            </button>
          </div>
        </div>
      } @else {
        <div class="partner-card">
          <div class="section-header compact">
            <span class="eyebrow highlight">{{ stageLabel }}</span>
            <strong class="payout-value">{{ activeRide.paymentMethod }} · ₹{{ activeRide.fare }}</strong>
          </div>
          <h3>{{ activeRide.pickupName }} → {{ activeRide.dropoffName }}</h3>
          <p class="muted-note">
            {{ activeRide.distanceKm }} km · {{ activeRide.tierName }}
          </p>

          @if (activeRide.status === 'arrived') {
            <div class="otp-verify">
              <label for="input-driver-otp">Enter Rider's 4-digit Start PIN</label>
              <p class="muted-note" style="margin: 2px 0 8px;">
                Ask the passenger for the 4-digit PIN displayed on their Rider screen (5 attempts max).
              </p>
              <div class="promo-box">
                <input
                  id="input-driver-otp"
                  type="text"
                  inputmode="numeric"
                  maxlength="4"
                  placeholder="4-digit PIN"
                  [(ngModel)]="otpInput"
                  (keyup.enter)="submitOtp()"
                />
                <button id="btn-verify-otp" type="button" class="primary-btn compact-btn" (click)="submitOtp()">
                  Start Trip
                </button>
              </div>
              @if (otpError) {
                <p id="driver-otp-error" class="inline-error" role="alert">{{ otpError }}</p>
              }
            </div>
          } @else {
            <button id="btn-driver-action" type="button" class="primary-btn" (click)="driverAdvance.emit()">
              {{ activeRide.status === 'enroute_pickup' ? 'Mark Arrived at Pickup' : 'Complete Drop-off & Collect Fare' }}
            </button>
          }
        </div>
      }
    }
  `,
})
export class DriverPanelComponent {
  @Input() profile: DriverProfile | null = null;
  @Input() activeRide: Ride | null = null;
  @Input() otpError: string | null = null;

  @Output() toggleOnline = new EventEmitter<void>();
  @Output() simulateRequest = new EventEmitter<void>();
  @Output() acceptRide = new EventEmitter<void>();
  @Output() declineRide = new EventEmitter<void>();
  @Output() verifyOtp = new EventEmitter<string>();
  @Output() driverAdvance = new EventEmitter<void>();

  otpInput = '';

  get stageLabel(): string {
    if (!this.activeRide) return '';
    if (this.activeRide.status === 'enroute_pickup') return 'Navigate to Pickup';
    if (this.activeRide.status === 'arrived') return 'Arrived · Verify Rider PIN';
    return 'Trip In Progress';
  }

  submitOtp(): void {
    this.verifyOtp.emit(this.otpInput);
  }
}
