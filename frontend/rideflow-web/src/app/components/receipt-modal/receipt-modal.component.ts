import { Component, EventEmitter, Input, OnChanges, Output } from '@angular/core';
import { Ride } from '../../models/rideflow.models';

@Component({
  selector: 'app-receipt-modal',
  standalone: true,
  template: `
    @if (ride) {
      <div id="receipt-modal" class="modal-backdrop" role="dialog" aria-modal="true" aria-labelledby="receipt-title">
        <div class="modal-card">
          <p class="eyebrow highlight">Trip Completed</p>
          <h2 id="receipt-title">You've arrived!</h2>
          <p class="muted-note">{{ ride.pickupName }} → {{ ride.dropoffName }} ({{ ride.distanceKm }} km)</p>

          <div class="receipt-breakdown">
            <div class="receipt-line">
              <span>Base &amp; distance fare</span>
              <span>₹{{ ride.rawFare || ride.fare }}</span>
            </div>
            @if (ride.discount > 0) {
              <div class="receipt-line">
                <span>Promo discount</span>
                <span>-₹{{ ride.discount }}</span>
              </div>
            }
            <div class="receipt-line total">
              <span>Total paid ({{ ride.paymentMethod }})</span>
              <strong id="receipt-total">₹{{ ride.fare + selectedTip }}</strong>
            </div>
          </div>

          <div class="rating-section">
            <p class="rating-prompt">Rate your driver, <strong>{{ ride.driverName }}</strong></p>
            <div class="star-picker" role="radiogroup" aria-label="Driver star rating">
              @for (star of stars; track star) {
                <button
                  type="button"
                  class="star-btn"
                  [class.active]="star <= selectedRating"
                  (click)="selectedRating = star"
                >
                  ★
                </button>
              }
            </div>
          </div>

          <div class="tip-section">
            <span class="muted-note">Add a tip (100% goes to driver)</span>
            <div class="tip-options">
              @for (tip of tipChoices; track tip) {
                <button
                  type="button"
                  class="tip-btn"
                  [class.active]="selectedTip === tip"
                  (click)="selectedTip = tip"
                >
                  {{ tip === 0 ? 'No tip' : '₹' + tip }}
                </button>
              }
            </div>
          </div>

          <button
            id="btn-submit-receipt"
            type="button"
            class="primary-btn"
            (click)="submitReceipt.emit({ rideId: ride.id, rating: selectedRating, tip: selectedTip, payNow: isRazorpayMethod(ride) })"
          >
            {{ isRazorpayMethod(ride) ? 'Save Tip & Pay ₹' + (ride.fare + selectedTip) + ' via Razorpay' : 'Done & Save Receipt' }}
          </button>
        </div>
      </div>
    }
  `,
})
export class ReceiptModalComponent implements OnChanges {
  @Input() ride: Ride | null = null;
  @Output() submitReceipt = new EventEmitter<{ rideId: string; rating: number; tip: number; payNow?: boolean }>();

  readonly stars = [1, 2, 3, 4, 5];
  readonly tipChoices = [0, 20, 50, 100];
  selectedRating = 5;
  selectedTip = 0;

  ngOnChanges(): void {
    this.selectedRating = 5;
    this.selectedTip = 0;
  }

  isRazorpayMethod(ride: Ride): boolean {
    return ride.paymentMethod === 'UPI' || ride.paymentMethod === 'Card';
  }
}
