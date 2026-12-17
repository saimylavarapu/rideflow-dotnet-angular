import { Component, OnInit, inject } from '@angular/core';
import { RideFlowStateService } from '../../services/rideflow-state.service';
import { TripsPanelComponent } from '../../components/trips-panel/trips-panel.component';

@Component({
  selector: 'app-trips-page',
  standalone: true,
  imports: [TripsPanelComponent],
  template: `
    <app-trips-panel
      [rides]="state.rides()"
      (rebook)="state.rebookRide($event)"
    />
  `,
})
export class TripsPageComponent implements OnInit {
  readonly state = inject(RideFlowStateService);

  ngOnInit(): void {
    this.state.refreshRides();
  }
}
