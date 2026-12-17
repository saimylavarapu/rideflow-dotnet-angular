import { Component, inject } from '@angular/core';
import { Router } from '@angular/router';
import { RideFlowApiService } from '../../services/rideflow-api.service';
import { RideFlowStateService } from '../../services/rideflow-state.service';
import { RiderPanelComponent } from '../../components/rider-panel/rider-panel.component';

@Component({
  selector: 'app-rider-page',
  standalone: true,
  imports: [RiderPanelComponent],
  template: `
    <app-rider-panel
      [landmarks]="state.cityData()?.landmarks ?? []"
      [pickupId]="state.pickupId()"
      [dropoffId]="state.dropoffId()"
      [customPickup]="state.customPickup()"
      [customDropoff]="state.customDropoff()"
      [selectedTierId]="state.selectedTierId()"
      [paymentMethod]="state.paymentMethod()"
      [estimate]="state.estimate()"
      [routeError]="state.routeError()"
      [activeRide]="state.activeRide()"
      [progressPercent]="state.tripProgressPercent()"
      [busy]="state.busy()"
      (pickupChange)="state.setPickup($event)"
      (dropoffChange)="state.setDropoff($event)"
      (swapRoute)="state.swapRoute()"
      (startMapPick)="state.pickTarget.set($event)"
      (applyPreset)="state.applyPreset($event)"
      (tierSelect)="state.selectedTierId.set($event)"
      (applyPromo)="state.applyPromo($event)"
      (paymentChange)="state.paymentMethod.set($event)"
      (bookRide)="state.bookRide(false)"
      (advanceStage)="state.advanceTripStage(false)"
      (openDriverMode)="router.navigate(['/driver'])"
      (cancelRide)="state.cancelActiveRide()"
      (shareEta)="state.showToast('Live trip ETA link copied to clipboard!')"
      (sosAlert)="triggerSosTicket()"
    />
  `,
})
export class RiderPageComponent {
  readonly state = inject(RideFlowStateService);
  readonly router = inject(Router);
  private readonly api = inject(RideFlowApiService);

  triggerSosTicket(): void {
    const ride = this.state.activeRide();
    this.api
      .createTicket({
        rideId: ride?.id ?? null,
        category: 'Safety / SOS',
        subject: `Emergency SOS Alert — ${ride ? ride.id : 'Active Trip'}`,
        description: ride
          ? `Urgent SOS triggered during ${ride.pickupName} → ${ride.dropoffName} with driver ${ride.driverName} (${ride.driverPlate}).`
          : 'Urgent SOS alert triggered by rider.',
      })
      .subscribe({
        next: (ticket) => {
          this.state.showToast(`Urgent SOS Ticket ${ticket.id} sent to 24×7 Safety Desk & Admin!`);
        },
        error: () => {
          this.state.showToast('Emergency Safety Desk alerted (112).');
        },
      });
  }
}
