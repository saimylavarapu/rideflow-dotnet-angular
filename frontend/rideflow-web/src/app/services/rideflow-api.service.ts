import { Injectable, inject } from '@angular/core';
import { HttpClient } from '@angular/common/http';
import { Observable } from 'rxjs';
import {
  AdminOverviewResponse,
  AuthResponse,
  CityDataResponse,
  CreateRideRequest,
  CreateRideResponse,
  CreateTicketRequest,
  DriverProfile,
  FareEstimateRequest,
  FareEstimateResponse,
  HelplineInfoResponse,
  LoginRequest,
  MyPaymentsResponse,
  PaymentTransaction,
  PlaceSearchResult,
  PlatformSetting,
  RazorpayOrderResponse,
  RazorpayVerifyResponse,
  RegisterRequest,
  Ride,
  RideMutationResponse,
  SupportTicket,
  UserSummary,
  VerifyRazorpayPaymentRequest,
  WithdrawResponse,
} from '../models/rideflow.models';

@Injectable({ providedIn: 'root' })
export class RideFlowApiService {
  private readonly http = inject(HttpClient);
  private readonly baseUrl = '/api';

  // Auth
  register(request: RegisterRequest): Observable<AuthResponse> {
    return this.http.post<AuthResponse>(`${this.baseUrl}/auth/register`, request);
  }

  login(request: LoginRequest): Observable<AuthResponse> {
    return this.http.post<AuthResponse>(`${this.baseUrl}/auth/login`, request);
  }

  me(): Observable<UserSummary> {
    return this.http.get<UserSummary>(`${this.baseUrl}/auth/me`);
  }

  // Map & Routing
  getCityData(): Observable<CityDataResponse> {
    return this.http.get<CityDataResponse>(`${this.baseUrl}/map/city-data`);
  }

  searchPlaces(query: string): Observable<PlaceSearchResult[]> {
    return this.http.get<PlaceSearchResult[]>(
      `${this.baseUrl}/map/search?q=${encodeURIComponent(query)}`
    );
  }

  estimateFares(request: FareEstimateRequest): Observable<FareEstimateResponse> {
    return this.http.post<FareEstimateResponse>(`${this.baseUrl}/rides/estimate`, request);
  }

  // Rides
  getRides(): Observable<Ride[]> {
    return this.http.get<Ride[]>(`${this.baseUrl}/rides`);
  }

  getActiveRide(): Observable<CreateRideResponse | null> {
    return this.http.get<CreateRideResponse | null>(`${this.baseUrl}/rides/active`);
  }

  createRide(request: CreateRideRequest): Observable<CreateRideResponse> {
    return this.http.post<CreateRideResponse>(`${this.baseUrl}/rides`, request);
  }

  updateRideStatus(
    id: string,
    status: Ride['status'],
    fromDriver = false
  ): Observable<RideMutationResponse> {
    return this.http.patch<RideMutationResponse>(
      `${this.baseUrl}/rides/${encodeURIComponent(id)}/status`,
      { status, fromDriver }
    );
  }

  verifyOtp(id: string, otp: string): Observable<RideMutationResponse> {
    return this.http.post<RideMutationResponse>(
      `${this.baseUrl}/rides/${encodeURIComponent(id)}/verify-otp`,
      { otp }
    );
  }

  rateRide(id: string, rating: number, tip: number): Observable<RideMutationResponse> {
    return this.http.post<RideMutationResponse>(
      `${this.baseUrl}/rides/${encodeURIComponent(id)}/rate`,
      { rating, tip }
    );
  }

  // Driver Partner (Requires Driver Role JWT)
  getDriverProfile(): Observable<DriverProfile> {
    return this.http.get<DriverProfile>(`${this.baseUrl}/driver/profile`);
  }

  updateDriverStatus(online: boolean): Observable<DriverProfile> {
    return this.http.patch<DriverProfile>(`${this.baseUrl}/driver/status`, { online });
  }

  // Payments & Ledger
  getMyPayments(): Observable<MyPaymentsResponse> {
    return this.http.get<MyPaymentsResponse>(`${this.baseUrl}/payments/my`);
  }

  createRazorpayOrder(rideId: string): Observable<RazorpayOrderResponse> {
    return this.http.post<RazorpayOrderResponse>(`${this.baseUrl}/payments/razorpay/create-order`, {
      rideId,
    });
  }

  verifyRazorpayPayment(request: VerifyRazorpayPaymentRequest): Observable<RazorpayVerifyResponse> {
    return this.http.post<RazorpayVerifyResponse>(`${this.baseUrl}/payments/razorpay/verify`, request);
  }

  withdrawDriverWallet(): Observable<WithdrawResponse> {
    return this.http.post<WithdrawResponse>(`${this.baseUrl}/payments/driver/withdraw`, {});
  }

  // Rider Support & Helpline
  getHelpline(): Observable<HelplineInfoResponse> {
    return this.http.get<HelplineInfoResponse>(`${this.baseUrl}/support/helpline`);
  }

  getMyTickets(): Observable<SupportTicket[]> {
    return this.http.get<SupportTicket[]>(`${this.baseUrl}/support/tickets/my`);
  }

  createTicket(request: CreateTicketRequest): Observable<SupportTicket> {
    return this.http.post<SupportTicket>(`${this.baseUrl}/support/tickets`, request);
  }

  // Admin Management Portal (Requires Admin Role JWT)
  getAdminOverview(): Observable<AdminOverviewResponse> {
    return this.http.get<AdminOverviewResponse>(`${this.baseUrl}/admin/overview`);
  }

  updateCommission(commissionPercent: number): Observable<PlatformSetting> {
    return this.http.patch<PlatformSetting>(`${this.baseUrl}/admin/settings/commission`, {
      commissionPercent,
    });
  }

  settleDriverPayout(driverUserId: string): Observable<WithdrawResponse> {
    return this.http.post<WithdrawResponse>(
      `${this.baseUrl}/admin/payouts/${encodeURIComponent(driverUserId)}/settle`,
      {}
    );
  }

  refundTransaction(transactionId: string): Observable<PaymentTransaction> {
    return this.http.post<PaymentTransaction>(
      `${this.baseUrl}/admin/transactions/${encodeURIComponent(transactionId)}/refund`,
      {}
    );
  }

  updateTicket(id: string, status: string, adminNote: string | null): Observable<SupportTicket> {
    return this.http.patch<SupportTicket>(
      `${this.baseUrl}/admin/tickets/${encodeURIComponent(id)}`,
      { status, adminNote }
    );
  }

  updateDriverAccountStatus(
    driverUserId: string,
    accountStatus: 'Approved' | 'Suspended'
  ): Observable<DriverProfile> {
    return this.http.patch<DriverProfile>(
      `${this.baseUrl}/admin/drivers/${encodeURIComponent(driverUserId)}/status`,
      { accountStatus }
    );
  }
}
