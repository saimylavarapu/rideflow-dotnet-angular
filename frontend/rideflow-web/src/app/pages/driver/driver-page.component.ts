import { Component, OnInit, inject } from '@angular/core';
import { RideFlowStateService } from '../../services/rideflow-state.service';
import { DriverPanelComponent } from '../../components/driver-panel/driver-panel.component';

@Component({
  selector: 'app-driver-page',
  standalone: true,
  imports: [DriverPanelComponent],
  template: `
    <app-driver-panel
      [profile]="state.driverProfile()"
      [activeRide]="state.activeRide()"
      [otpError]="state.otpError()"
      (toggleOnline)="state.toggleDriverOnline()"
      (simulateRequest)="state.simulateIncomingRequest()"
      (acceptRide)="state.advanceTripStage(true)"
      (declineRide)="state.cancelActiveRide('Offer declined — waiting for next ride')"
      (verifyOtp)="state.verifyOtp($event)"
      (driverAdvance)="state.advanceTripStage(true)"
    />
  `,
})
export class DriverPageComponent implements OnInit {
  readonly state = inject(RideFlowStateService);

  ngOnInit(): void {
    this.state.syncAuthenticatedData();
  }
}
