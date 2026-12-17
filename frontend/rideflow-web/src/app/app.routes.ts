import { Routes } from '@angular/router';
import { adminRoleGuard, authGuard, driverRoleGuard } from './guards/auth.guard';
import { RiderPageComponent } from './pages/rider/rider-page.component';
import { DriverPageComponent } from './pages/driver/driver-page.component';
import { TripsPageComponent } from './pages/trips/trips-page.component';
import { PaymentsPageComponent } from './pages/payments/payments-page.component';
import { HelpPageComponent } from './pages/help/help-page.component';
import { AdminPageComponent } from './pages/admin/admin-page.component';
import { LoginPageComponent } from './pages/login/login-page.component';

export const routes: Routes = [
  { path: '', redirectTo: 'rider', pathMatch: 'full' },
  { path: 'rider', component: RiderPageComponent },
  { path: 'driver', component: DriverPageComponent, canActivate: [driverRoleGuard] },
  { path: 'trips', component: TripsPageComponent, canActivate: [authGuard] },
  { path: 'payments', component: PaymentsPageComponent, canActivate: [authGuard] },
  { path: 'help', component: HelpPageComponent },
  { path: 'admin', component: AdminPageComponent, canActivate: [adminRoleGuard] },
  { path: 'login', component: LoginPageComponent },
  { path: '**', redirectTo: 'rider' },
];
