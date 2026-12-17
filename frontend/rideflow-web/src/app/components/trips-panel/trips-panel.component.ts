import { Component, EventEmitter, Input, Output } from '@angular/core';
import { DatePipe } from '@angular/common';
import { Ride } from '../../models/rideflow.models';

@Component({
  selector: 'app-trips-panel',
  standalone: true,
  imports: [DatePipe],
  template: `
    <div class="section-header">
      <h2>Recent Trips</h2>
      <span id="trips-count-badge" class="pill-metric">
        {{ rides.length }} ride{{ rides.length === 1 ? '' : 's' }}
      </span>
    </div>

    @if (!rides.length) {
      <p class="muted-note">No rides yet. Book your first trip from the Rider tab.</p>
    } @else {
      <div id="trips-list" class="trips-list">
        @for (ride of rides; track ride.id) {
          <article class="trip-history-card">
            <div class="trip-history-top">
              <span class="trip-history-route">{{ ride.pickupName }} → {{ ride.dropoffName }}</span>
              <span class="trip-history-fare">
                {{ ride.status === 'cancelled' ? 'Cancelled' : '₹' + (ride.fare + ride.tip) }}
              </span>
            </div>
            <div class="trip-history-meta">
              <span>{{ ride.tierName }} · {{ ride.distanceKm }} km · {{ ride.paymentMethod }}</span>
              <span>{{ ride.rating ? '★ ' + ride.rating : (ride.createdAt | date:'d MMM, h:mm a') }}</span>
            </div>
            <div class="trip-history-meta">
              <span>{{ ride.driverName }} · {{ ride.createdAt | date:'d MMM, h:mm a' }}</span>
              <button type="button" class="mini-btn" (click)="rebook.emit(ride)">Rebook</button>
            </div>
          </article>
        }
      </div>
    }
  `,
})
export class TripsPanelComponent {
  @Input() rides: Ride[] = [];
  @Output() rebook = new EventEmitter<Ride>();
}
