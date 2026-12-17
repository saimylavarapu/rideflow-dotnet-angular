# RideFlow — Full-Stack 3-Role Uber-Style Platform (.NET 8 Web API + Angular 19)

A complete **Rider + Driver + Admin** ride-hailing platform built with:

- **Backend:** ASP.NET Core 8 Web API, **Entity Framework Core 8 + SQLite**, **JWT Bearer Authentication & 3-Role RBAC (`Rider` / `Driver` / `Admin`)**, **ASP.NET Core SignalR (`RideHub`)**, **Free OSRM Real Road Routing & OpenStreetMap Nominatim Search Proxy** (with offline fallback), live **Platform Commission % & Payout Ledger**, **Rider Helpline & Support Tickets**, and **Swagger/OpenAPI** with Bearer Auth.
- **Frontend:** **Angular 19** Standalone Components, **Interactive OpenStreetMap (Leaflet)** with live place search, click-anywhere pinning & browser GPS locate, Signals, **Angular Router + Functional Route Guards (`authGuard`, `driverRoleGuard`, `adminRoleGuard`)**, **JWT `HttpInterceptorFn`**, and **`@microsoft/signalr`** real-time updates.

## Seeded Demo Accounts (SQLite)

Created automatically on first startup in `backend/RideFlow.Api/Data/rideflow.db`:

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
├── backend/RideFlow.Api/
│   ├── Program.cs                        # EF Core SQLite, JWT Auth, SignalR, Swagger Bearer, SPA hosting
│   ├── Data/RideFlowDbContext.cs         # Users, DriverProfiles, Rides, PlatformSettings, PaymentTransactions, DriverPayouts, SupportTickets
│   ├── Hubs/RideHub.cs                   # SignalR (/hubs/rides)
│   ├── Models/                           # AuthModels, CityModels, RideModels, PlatformModels
│   ├── Dtos/RideDtos.cs
│   ├── Services/                         # RoutingService (Dijkstra), EfRideStoreService, JwtTokenService
│   └── Controllers/
│       ├── AuthController.cs             # Register, Login, Me
│       ├── MapController.cs              # City graph & shortest-path route
│       ├── RidesController.cs            # Estimate, Book, Lifecycle, OTP Verify, Rate + Auto Payment Ledger
│       ├── DriverController.cs           # Partner profile & Online/Offline (with Suspension check)
│       ├── PaymentsController.cs         # Rider/Driver transaction history & Driver UPI withdrawal
│       ├── SupportController.cs          # 24x7 Helpline, FAQs, Rider Support & Urgent SOS tickets
│       └── AdminController.cs            # Overview KPIs, Commission %, Payout Settlement, Refunds, Tickets, Driver Moderation
└── frontend/rideflow-web/
    ├── proxy.conf.json                   # Proxies /api and /hubs (WebSockets) to :5050
    └── src/app/
        ├── app.routes.ts                 # /rider, /driver, /trips, /payments, /help, /admin, /login
        ├── guards/auth.guard.ts          # authGuard, driverRoleGuard, adminRoleGuard
        ├── interceptors/auth.interceptor.ts
        ├── services/                     # AuthService, RideFlowApiService, RideRealtimeService, RideFlowStateService
        ├── pages/                        # rider, driver, trips, payments, help, admin, login
        └── components/                   # city-map, rider-panel, driver-panel, trips-panel, receipt-modal
```

## Running Locally

### Option A: Development Mode (2 Terminals)
```bash
# Terminal 1 — ASP.NET Core 8 API + SignalR + Swagger (:5050)
cd backend/RideFlow.Api
dotnet run

# Terminal 2 — Angular 19 Dev Server (:4200 with /api & /hubs proxy)
cd frontend/rideflow-web
npm start
```

### Option B: Unified Single-Server Build
```bash
cd frontend/rideflow-web
npm run build:api
cd ../../backend/RideFlow.Api
dotnet run
```

Open `http://localhost:5050` for the Angular app and `http://localhost:5050/swagger` for Swagger UI (click **Authorize** to paste a JWT token from `/api/auth/login`).
