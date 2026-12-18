import { Component, OnInit, inject, signal } from '@angular/core';
import { NavigationEnd, Router, RouterLink, RouterLinkActive, RouterOutlet } from '@angular/router';
import { filter } from 'rxjs';
import { AuthService } from './services/auth.service';
import { RideRealtimeService } from './services/ride-realtime.service';
import { RideFlowStateService } from './services/rideflow-state.service';
import { CityMapComponent } from './components/city-map/city-map.component';
import { ReceiptModalComponent } from './components/receipt-modal/receipt-modal.component';
import { RazorpayCheckoutModalComponent } from './components/razorpay-checkout-modal/razorpay-checkout-modal.component';

@Component({
  selector: 'app-root',
  standalone: true,
  imports: [
    RouterOutlet,
    RouterLink,
    RouterLinkActive,
    CityMapComponent,
    ReceiptModalComponent,
    RazorpayCheckoutModalComponent,
  ],
  templateUrl: './app.component.html',
  styleUrl: './app.component.css',
})
export class AppComponent implements OnInit {
  readonly auth = inject(AuthService);
  readonly realtime = inject(RideRealtimeService);
  readonly state = inject(RideFlowStateService);
  private readonly router = inject(Router);

  readonly isAdminRoute = signal<boolean>(false);

  ngOnInit(): void {
    this.state.init();
    this.isAdminRoute.set(this.router.url.startsWith('/admin'));
    this.router.events
      .pipe(filter((e): e is NavigationEnd => e instanceof NavigationEnd))
      .subscribe((ev) => {
        this.isAdminRoute.set(ev.urlAfterRedirects.startsWith('/admin'));
      });
  }

  onSignOut(): void {
    this.auth.logout();
    this.state.onAuthChanged();
    this.state.showToast('Signed out');
    this.router.navigate(['/rider']);
  }
}
