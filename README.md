# RideFlow — Full-Stack 3-Role Uber-Style Platform (.NET 8 Web API + Angular 19)

A complete **Rider + Driver + Admin** ride-hailing platform built with:

- **Backend:** ASP.NET Core 8 Web API, **Entity Framework Core 8 + SQLite (with formal EF Core Migrations)**, **JWT Bearer Authentication & 3-Role RBAC (`Rider` / `Driver` / `Admin`)**, **Scoped ASP.NET Core SignalR Groups (`user:{id}`, `role:Driver`, `role:Admin`)**, **Free OSRM Real Road Routing & OpenStreetMap Nominatim Search Proxy** (with offline fallback), live **Platform Commission % & Payout Ledger**, **Rider Helpline & Support Tickets**, **Auth Rate Limiting**, **HTTP Security Headers**, and **Swagger/OpenAPI** with Bearer Auth.
- **Frontend:** **Angular 19** Standalone Components, **Interactive OpenStreetMap (Leaflet)** with live place search, click-anywhere pinning & browser GPS locate, Signals, **Angular Router + Functional Route Guards (`authGuard`, `driverRoleGuard`, `adminRoleGuard`)**, **JWT `HttpInterceptorFn`**, and **`@microsoft/signalr`** real-time updates.
- **Automated Tests:** **xUnit Integration Test Suite** (`tests/RideFlow.Api.Tests`) using `WebApplicationFactory<Program>` against isolated migrated SQLite databases.

## Production Hardening Highlights (Phase 1)

- **Strict Multi-User Privacy & Ownership:** Riders only see and mutate their own rides, payments, and support tickets (`403 Forbidden` on cross-user ride actions); Drivers see only their own trips/payouts and unassigned incoming offers.
- **Scoped SignalR Groups (`RideHub`):** Authenticated connections automatically join `user:{userId}`, `role:Driver`, and `role:Admin` groups so real-time ride/payment/ticket events never leak across users.
- **Secure Ride OTP Lifecycle:** 4-digit PINs are masked (`••••`) in all Driver HTTP responses and SignalR broadcasts, expire after 15 minutes, never echo in wrong-PIN errors, and lock out after 5 failed attempts (`429 Too Many Requests`).
- **Production Security Guards:** Fixed-window rate limiting on `/api/auth/*`, HTTP security headers (`X-Content-Type-Options`, `X-Frame-Options`, `Referrer-Policy`), configurable `Swagger:Enabled` and `SeedDemoData`, and mandatory `RIDEFLOW_JWT_KEY` (≥32 chars) in Production.
- **Formal EF Core 8 Migrations:** Schema changes live in `backend/RideFlow.Api/Data/Migrations/` and apply automatically via `db.Database.MigrateAsync()`.

## Seeded Demo Accounts (SQLite — `SeedDemoData: true`)

Created automatically in Development in `backend/RideFlow.Api/Data/rideflow.db`:

| Role | Email | Password | Portal Access |
| --- | --- | --- | --- |
| **Rider** | `rider@rideflow.in` | `Rider@123` | `/rider`, `/trips`, `/payments`, `/help` |
| **Driver** | `driver@rideflow.in` | `Driver@123` | `/driver`, `/payments` (UPI Wallet & Withdrawals), `/trips`, `/help` |
| **Admin** | `admin@rideflow.in` | `Admin@123` | `/admin` (Revenue KPIs, Live Commission %, Refunds, Driver Payouts, Fleet Moderation, Support Tickets) |

## How Platform Commission (%) & Payments Work

1. **Online Rides (UPI / Card / Wallet):** Full fare settles to the platform ledger (`PaymentTransactions`). RideFlow retains the live **Admin Commission %** (default **18%**) and credits **82% + 100% of tips** into `DriverProfile.WalletBalance`.
2. **Cash Rides:** Driver collects the full cash fare directly, so the platform records a **`-Commission` debit** on `DriverProfile.WalletBalance` (settled against online rides).
3. **Driver Payouts & Refunds:** Drivers can withdraw positive wallet balances via UPI (`POST /api/payments/driver/withdraw`), or Admins can settle driver payouts (`POST /api/admin/payouts/{driverUserId}/settle`) and issue rider refunds (`POST /api/admin/transactions/{id}/refund`).
4. **Live Commission Control:** Admins can update the platform commission percentage live from `/admin` (`PATCH /api/admin/settings/commission`, `1%–50%`); every newly completed ride immediately uses the new split.

## Solution Architecture

```text
rideflow-dotnet-angular/
├── RideFlow.sln
├── dotnet-tools.json                     # Local dotnet-ef 8.0.11 tool manifest
├── backend/RideFlow.Api/
│   ├── Program.cs                        # EF Core Migrations, JWT Auth, Rate Limiting, Security Headers, SignalR, SPA hosting
│   ├── Data/
│   │   ├── RideFlowDbContext.cs          # Users, DriverProfiles, Rides, PlatformSettings, PaymentTransactions, DriverPayouts, SupportTickets
│   │   └── Migrations/                   # Formal EF Core 8 Migrations (InitialRideFlowSchema)
│   ├── Hubs/RideHub.cs                   # Scoped SignalR groups (/hubs/rides)
│   ├── Models/                           # AuthModels, CityModels, RideModels, PlatformModels
│   ├── Dtos/RideDtos.cs
│   ├── Services/                         # RoutingService (OSRM/Nominatim + Dijkstra fallback), EfRideStoreService, JwtTokenService
│   └── Controllers/
│       ├── AuthController.cs             # Register, Login, Me (rate-limited)
│       ├── MapController.cs              # City landmarks, OSRM road route & Nominatim place search
│       ├── RidesController.cs            # Estimate, Book, Lifecycle, Masked OTP Verify (5-attempt lockout), Rate + Payment Ledger
│       ├── DriverController.cs           # Partner profile & Online/Offline (with Suspension check)
│       ├── PaymentsController.cs         # Per-user Rider/Driver transaction history & Driver UPI withdrawal
│       ├── SupportController.cs          # 24x7 Helpline, FAQs, Rider Support & Urgent SOS tickets
│       └── AdminController.cs            # Overview KPIs, Commission %, Payout Settlement, Refunds, Tickets, Driver Moderation
├── tests/RideFlow.Api.Tests/
│   ├── RideFlowWebFactory.cs             # Isolated WebApplicationFactory with temp migrated SQLite DB
│   ├── AuthAndRbacTests.cs               # Health headers, Login/Register, 3-role RBAC, Production JWT guard
│   ├── RideOtpAndPrivacyTests.cs         # Per-user isolation, 403 hijack checks, Driver OTP masking & 5-attempt lockout
│   └── AdminAndPaymentsTests.cs          # Live Commission %, UPI credit vs Cash debit, Payouts, Refunds, Suspension, SOS tickets
└── frontend/rideflow-web/
    ├── proxy.conf.json                   # Proxies /api and /hubs (WebSockets) to :5050
    └── src/app/
        ├── app.routes.ts                 # /rider, /driver, /trips, /payments, /help, /admin, /login
        ├── guards/auth.guard.ts          # authGuard, driverRoleGuard, adminRoleGuard
        ├── interceptors/auth.interceptor.ts
        ├── services/                     # AuthService, RideFlowApiService, RideRealtimeService, RideFlowStateService
        ├── pages/                        # rider, driver, trips, payments, help, admin, login
        └── components/                   # city-map (OpenStreetMap/Leaflet), rider-panel, driver-panel, trips-panel, receipt-modal
```

## Running Locally & Testing

### Run Automated xUnit Integration Tests
```bash
dotnet test RideFlow.sln
```

### Add a New EF Core Migration
```bash
dotnet tool restore
ASPNETCORE_ENVIRONMENT=Development dotnet tool run dotnet-ef migrations add <MigrationName> --project backend/RideFlow.Api --output-dir Data/Migrations
```

### Option A: Development Mode (2 Terminals)
```bash
# Terminal 1 — ASP.NET Core 8 API + SignalR + Swagger (:5050)
cd backend/RideFlow.Api
ASPNETCORE_ENVIRONMENT=Development dotnet run

# Terminal 2 — Angular 19 Dev Server (:4200 with /api & /hubs proxy)
cd frontend/rideflow-web
npm start
```

### Option B: Unified Single-Server Build
```bash
cd frontend/rideflow-web
npm run build:api
cd ../../backend/RideFlow.Api
ASPNETCORE_ENVIRONMENT=Development dotnet run
```

## Phase 2A — Razorpay UPI/Card Checkout & Webhook Settlement

- **Order Creation (`POST /api/payments/razorpay/create-order`):** Creates a Razorpay order in paise (`INR`) for completed or active UPI/Card rides (enforcing Rider ownership and rejecting Cash rides).
- **Cryptographic HMAC-SHA256 Verification (`POST /api/payments/razorpay/verify`):** Verifies `HMAC-SHA256(KeySecret, orderId + "|" + paymentId)` in constant time (`CryptographicOperations.FixedTimeEquals`) before crediting `DriverProfile.WalletBalance` idempotently.
- **Signed Webhook Capture (`POST /api/payments/razorpay/webhook`):** Validates the `X-Razorpay-Signature` header (`HMAC-SHA256(WebhookSecret, rawBody)`), rejects tampered webhooks with `401 Unauthorized`, and idempotently settles `payment.captured` / `order.paid` events (never double-credits).
- **Gateway Refunds (`POST /api/admin/transactions/{id}/refund`):** Calls Razorpay's Refund API on captured payments, stores `GatewayRefundId` (`rfnd_...`), and claws back driver wallet credit.
- **Sandbox vs Live Mode:** Runs in cryptographic HMAC Sandbox mode locally without keys; set `RAZORPAY_KEY_ID`, `RAZORPAY_KEY_SECRET`, and `RAZORPAY_WEBHOOK_SECRET` to switch automatically to live `checkout.razorpay.com` popups and Razorpay REST APIs.

### Production Environment Variables
```bash
export ASPNETCORE_ENVIRONMENT=Production
export RIDEFLOW_JWT_KEY="replace-with-a-32-plus-character-cryptographic-secret"
export SeedDemoData=false
export Swagger__Enabled=false

# Optional: switch Razorpay from HMAC Sandbox to Live / Razorpay Test Keys
export RAZORPAY_KEY_ID="rzp_test_xxxxxxxxxxxx"
export RAZORPAY_KEY_SECRET="your_razorpay_key_secret"
export RAZORPAY_WEBHOOK_SECRET="your_razorpay_webhook_secret"
```
