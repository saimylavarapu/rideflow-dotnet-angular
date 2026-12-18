export type AppMode = 'rider' | 'driver' | 'trips' | 'payments' | 'help' | 'admin' | 'login';
export type PickTarget = 'pickup' | 'dropoff' | null;
export type UserRole = 'Rider' | 'Driver' | 'Admin';

export interface UserSummary {
  id: string;
  fullName: string;
  email: string;
  role: UserRole;
}

export interface AuthResponse {
  token: string;
  expiresAt: string;
  user: UserSummary;
}

export interface RegisterRequest {
  fullName: string;
  email: string;
  password: string;
  role: UserRole;
  vehicle?: string;
  plate?: string;
}

export interface LoginRequest {
  email: string;
  password: string;
}

export interface Landmark {
  id: string;
  name: string;
  area: string;
  lat: number;
  lng: number;
  tag: string;
}

export interface RoadEdge {
  fromId: string;
  toId: string;
  distanceKm: number;
}

export interface MapPoint {
  lat: number;
  lng: number;
}

export interface RouteResult {
  pathIds: string[];
  points: MapPoint[];
  distanceKm: number;
  estimatedDurationMin?: number | null;
  source?: string;
}

export interface PlaceSearchResult {
  id: string;
  name: string;
  area: string;
  lat: number;
  lng: number;
  isCustom: boolean;
}

export interface VehicleTier {
  id: string;
  code: string;
  name: string;
  subtitle: string;
  seats: number;
  etaOffsetMin: number;
  baseFare: number;
  perKm: number;
  perMin: number;
  minFare: number;
  speedKmph: number;
  badge: string;
}

export interface CityDataResponse {
  landmarks: Landmark[];
  roads: RoadEdge[];
  tiers: VehicleTier[];
  center: MapPoint;
}

export interface FareEstimateRequest {
  pickupId: string;
  dropoffId: string;
  surge: number;
  promoCode?: string | null;
  pickupLat?: number | null;
  pickupLng?: number | null;
  pickupName?: string | null;
  dropoffLat?: number | null;
  dropoffLng?: number | null;
  dropoffName?: string | null;
}

export interface TierEstimate {
  tierId: string;
  code: string;
  name: string;
  subtitle: string;
  seats: number;
  badge: string;
  pickupEtaMin: number;
  durationMin: number;
  rawFare: number;
  discount: number;
  finalFare: number;
}

export interface FareEstimateResponse {
  route: RouteResult;
  surge: number;
  appliedPromo: string | null;
  promoMessage: string | null;
  promoValid: boolean;
  estimates: TierEstimate[];
}

export interface DriverProfile {
  id?: number;
  userId: string;
  name: string;
  vehicle: string;
  plate: string;
  upiId: string;
  rating: number;
  online: boolean;
  accountStatus: 'Approved' | 'Suspended' | string;
  earningsToday: number;
  walletBalance: number;
  totalSettledPayouts: number;
  tripsToday: number;
}

export interface Ride {
  id: string;
  riderUserId?: string;
  driverUserId?: string | null;
  otp: string;
  pickupId: string;
  pickupName: string;
  pickupLat?: number | null;
  pickupLng?: number | null;
  dropoffId: string;
  dropoffName: string;
  dropoffLat?: number | null;
  dropoffLng?: number | null;
  tierId: string;
  tierName: string;
  distanceKm: number;
  durationMin: number;
  rawFare: number;
  discount: number;
  fare: number;
  tip: number;
  paymentMethod: string;
  status: 'searching' | 'enroute_pickup' | 'arrived' | 'in_trip' | 'completed' | 'cancelled';
  rating: number | null;
  driverName: string;
  driverRating: number;
  driverVehicle: string;
  driverPlate: string;
  driverControlled: boolean;
  createdAt: string;
}

export interface CreateRideRequest {
  pickupId: string;
  dropoffId: string;
  tierId: string;
  paymentMethod: string;
  surge: number;
  promoCode?: string | null;
  driverControlled?: boolean;
  pickupLat?: number | null;
  pickupLng?: number | null;
  pickupName?: string | null;
  dropoffLat?: number | null;
  dropoffLng?: number | null;
  dropoffName?: string | null;
}

export interface CreateRideResponse {
  ride: Ride;
  route: RouteResult;
  approachRoute: RouteResult | null;
}

export interface PlatformSetting {
  id: number;
  commissionPercent: number;
  helplinePhone: string;
  supportEmail: string;
  emergencyNumber: string;
  updatedBy: string;
  updatedAt: string;
}

export interface PaymentTransaction {
  id: string;
  rideId: string;
  riderUserId: string;
  riderName: string;
  driverUserId?: string | null;
  driverName: string;
  routeLabel: string;
  paymentMethod: string;
  gatewayProvider?: string;
  gatewayRef: string;
  gatewayOrderId?: string | null;
  gatewayPaymentId?: string | null;
  gatewaySignatureVerified?: boolean;
  paidAt?: string | null;
  gatewayRefundId?: string | null;
  grossAmount: number;
  commissionPercent: number;
  platformCommission: number;
  driverShare: number;
  tipAmount: number;
  driverWalletDelta: number;
  status: string;
  createdAt: string;
}

export interface DriverPayout {
  id: string;
  driverUserId: string;
  driverName: string;
  upiId: string;
  amount: number;
  status: string;
  settledBy: string;
  createdAt: string;
}

export interface SupportTicket {
  id: string;
  riderUserId: string;
  riderName: string;
  riderEmail: string;
  rideId?: string | null;
  category: string;
  priority: string;
  subject: string;
  description: string;
  status: string;
  adminNote?: string | null;
  createdAt: string;
  updatedAt: string;
}

export interface RideMutationResponse {
  ride: Ride;
  driverProfile: DriverProfile;
  transaction?: PaymentTransaction | null;
}

export interface HelplineInfoResponse {
  helplinePhone: string;
  supportEmail: string;
  emergencyNumber: string;
  commissionPercent: number;
  faqs: Array<{ question: string; answer: string }>;
}

export interface CreateTicketRequest {
  rideId?: string | null;
  category: string;
  subject: string;
  description: string;
}

export interface MyPaymentsResponse {
  role: string;
  commissionPercent: number;
  totalPaidByRider: number;
  driverProfile: DriverProfile | null;
  transactions: PaymentTransaction[];
  payouts: DriverPayout[];
}

export interface WithdrawResponse {
  payout: DriverPayout;
  driverProfile: DriverProfile;
}

export interface RazorpayOrderResponse {
  mode: 'live' | 'sandbox' | string;
  keyId: string;
  orderId: string;
  transactionId: string;
  rideId: string;
  amountPaise: number;
  amountInr: number;
  currency: string;
  customerName: string;
  customerEmail: string;
  description: string;
  sandboxPaymentId?: string | null;
  sandboxSignature?: string | null;
}

export interface VerifyRazorpayPaymentRequest {
  rideId: string;
  orderId: string;
  paymentId: string;
  signature: string;
}

export interface RazorpayVerifyResponse {
  transaction: PaymentTransaction;
  driverProfile: DriverProfile | null;
  alreadyCaptured: boolean;
}

export interface AdminMetrics {
  grossRideVolume: number;
  platformCommissionEarned: number;
  totalDriverShare: number;
  totalTips: number;
  pendingDriverPayouts: number;
  totalSettledPayouts: number;
  refundedAmount: number;
  completedRidesCount: number;
  openTicketsCount: number;
  totalUsersCount: number;
  commissionPercent: number;
}

export interface AdminOverviewResponse {
  metrics: AdminMetrics;
  settings: PlatformSetting;
  transactions: PaymentTransaction[];
  payouts: DriverPayout[];
  tickets: SupportTicket[];
  drivers: DriverProfile[];
}

export interface ActiveCarPosition {
  lat: number;
  lng: number;
  headingDeg: number;
}
