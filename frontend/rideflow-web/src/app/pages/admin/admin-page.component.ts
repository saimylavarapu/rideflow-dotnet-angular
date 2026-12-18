import { Component, OnDestroy, OnInit, inject, signal } from '@angular/core';
import { DatePipe } from '@angular/common';
import { FormsModule } from '@angular/forms';
import { HttpErrorResponse } from '@angular/common/http';
import { Subscription } from 'rxjs';
import { AdminOverviewResponse, DriverProfile, SupportTicket } from '../../models/rideflow.models';
import { RideFlowApiService } from '../../services/rideflow-api.service';
import { RideRealtimeService } from '../../services/ride-realtime.service';
import { RideFlowStateService } from '../../services/rideflow-state.service';

type AdminTab = 'overview' | 'transactions' | 'drivers' | 'tickets';

@Component({
  selector: 'app-admin-page',
  standalone: true,
  imports: [DatePipe, FormsModule],
  template: `
    <div id="admin-view" class="admin-shell">
      <div class="admin-topbar">
        <div>
          <p class="eyebrow highlight">Platform Owner Console</p>
          <h2>RideFlow Admin Management</h2>
        </div>
        <div class="mode-tabs" role="tablist">
          <button
            id="admin-tab-overview"
            type="button"
            class="mode-tab"
            [class.active]="tab() === 'overview'"
            (click)="tab.set('overview')"
          >
            Revenue &amp; %
          </button>
          <button
            id="admin-tab-transactions"
            type="button"
            class="mode-tab"
            [class.active]="tab() === 'transactions'"
            (click)="tab.set('transactions')"
          >
            Transactions
          </button>
          <button
            id="admin-tab-drivers"
            type="button"
            class="mode-tab"
            [class.active]="tab() === 'drivers'"
            (click)="tab.set('drivers')"
          >
            Drivers &amp; Payouts
          </button>
          <button
            id="admin-tab-tickets"
            type="button"
            class="mode-tab"
            [class.active]="tab() === 'tickets'"
            (click)="tab.set('tickets')"
          >
            Helpline ({{ overview()?.metrics?.openTicketsCount ?? 0 }})
          </button>
        </div>
      </div>

      @if (overview(); as ov) {
        <!-- KPI Cards -->
        <div class="kpi-grid">
          <div class="kpi-card">
            <span class="metric-label">Gross Ride Volume</span>
            <strong id="admin-kpi-gmv">₹{{ ov.metrics.grossRideVolume.toLocaleString('en-IN') }}</strong>
            <span class="muted-note">{{ ov.metrics.completedRidesCount }} completed rides</span>
          </div>
          <div class="kpi-card accent">
            <span class="metric-label">Platform Revenue ({{ ov.metrics.commissionPercent }}%)</span>
            <strong id="admin-kpi-commission">₹{{ ov.metrics.platformCommissionEarned.toLocaleString('en-IN') }}</strong>
            <span class="muted-note">Your net commission share</span>
          </div>
          <div class="kpi-card">
            <span class="metric-label">Pending Driver Payouts</span>
            <strong id="admin-kpi-pending">₹{{ ov.metrics.pendingDriverPayouts.toLocaleString('en-IN') }}</strong>
            <span class="muted-note">Settled: ₹{{ ov.metrics.totalSettledPayouts.toLocaleString('en-IN') }}</span>
          </div>
          <div class="kpi-card">
            <span class="metric-label">Open Support Tickets</span>
            <strong id="admin-kpi-tickets">{{ ov.metrics.openTicketsCount }}</strong>
            <span class="muted-note">Refunded: ₹{{ ov.metrics.refundedAmount.toLocaleString('en-IN') }}</span>
          </div>
        </div>

        <!-- TAB 1: REVENUE & COMMISSION % -->
        @if (tab() === 'overview') {
          <div class="admin-grid-2">
            <div class="partner-card">
              <div class="section-header compact">
                <h3>Platform Commission Split (%)</h3>
                <span class="pill-metric">Active: {{ ov.settings.commissionPercent }}%</span>
              </div>
              <p class="muted-note">
                Set the percentage RideFlow earns on every completed trip. Online UPI/Card rides automatically retain your % and credit {{ 100 - commissionInput }}% to the driver wallet; Cash rides debit your % from the driver wallet.
              </p>
              <div class="promo-box">
                <input
                  id="input-commission-pct"
                  type="number"
                  min="1"
                  max="50"
                  step="0.5"
                  [(ngModel)]="commissionInput"
                />
                <button
                  id="btn-save-commission"
                  type="button"
                  class="primary-btn compact-btn"
                  [disabled]="savingCommission()"
                  (click)="saveCommission()"
                >
                  {{ savingCommission() ? 'Saving...' : 'Update %' }}
                </button>
              </div>
              <p class="muted-note">
                Example on a ₹200 ride → Platform keeps <strong>₹{{ Math.round(200 * commissionInput / 100) }}</strong> · Driver gets <strong>₹{{ 200 - Math.round(200 * commissionInput / 100) }}</strong> (+ 100% tips).
              </p>
              <p class="muted-note">Last updated by {{ ov.settings.updatedBy }} · {{ ov.settings.updatedAt | date:'d MMM, h:mm a' }}</p>
            </div>

            <div class="partner-card">
              <h3>Money Flow Breakdown</h3>
              <div class="receipt-breakdown">
                <div class="receipt-line"><span>Total Driver Ride Share</span><strong>₹{{ ov.metrics.totalDriverShare.toLocaleString('en-IN') }}</strong></div>
                <div class="receipt-line"><span>Total Rider Tips (100% Driver)</span><strong>₹{{ ov.metrics.totalTips.toLocaleString('en-IN') }}</strong></div>
                <div class="receipt-line"><span>Platform Commission Earned</span><strong class="positive-text">₹{{ ov.metrics.platformCommissionEarned.toLocaleString('en-IN') }}</strong></div>
                <div class="receipt-line"><span>Registered Users (All Roles)</span><strong>{{ ov.metrics.totalUsersCount }}</strong></div>
              </div>
              <p class="muted-note">
                Helpline: <strong>{{ ov.settings.helplinePhone }}</strong> · {{ ov.settings.supportEmail }}
              </p>
            </div>
          </div>
        }

        <!-- TAB 2: TRANSACTIONS & REFUNDS -->
        @if (tab() === 'transactions') {
          <div class="section-header compact">
            <h3>All Platform Payment Transactions</h3>
            <span class="pill-metric">{{ ov.transactions.length }} total</span>
          </div>
          <div id="admin-transactions-list" class="ledger-list">
            @for (txn of ov.transactions; track txn.id) {
              <article class="ledger-card">
                <div class="ledger-top">
                  <div>
                    <span class="txn-id">{{ txn.id }}</span>
                    <span class="muted-note"> · {{ txn.rideId }} · Rider: {{ txn.riderName }} · Driver: {{ txn.driverName }}</span>
                  </div>
                  <div class="inline-actions">
                    @if (txn.gatewaySignatureVerified && txn.status === 'Paid') {
                      <span class="status-badge paid">HMAC Verified</span>
                    }
                    <span
                      class="status-badge"
                      [class.paid]="txn.status === 'Paid'"
                      [class.open]="txn.status === 'Pending Payment'"
                      [class.refunded]="txn.status === 'Refunded'"
                    >
                      {{ txn.status }}
                    </span>
                    @if (txn.status === 'Paid') {
                      <button
                        type="button"
                        class="mini-btn danger-mini"
                        (click)="refund(txn.id)"
                      >
                        Refund Rider
                      </button>
                    }
                  </div>
                </div>
                <div class="ledger-route">{{ txn.routeLabel }}</div>
                <div class="ledger-split">
                  <span>Gross: <strong>₹{{ txn.grossAmount }}</strong>{{ txn.tipAmount > 0 ? ' + ₹' + txn.tipAmount + ' tip' : '' }}</span>
                  <span class="positive-text">Platform ({{ txn.commissionPercent }}%): <strong>₹{{ txn.platformCommission }}</strong></span>
                  <span>Driver Share: <strong>₹{{ txn.driverShare }}</strong></span>
                  <span>Wallet Delta: <strong>{{ txn.driverWalletDelta >= 0 ? '+' : '' }}₹{{ txn.driverWalletDelta }}</strong></span>
                </div>
                <div class="ledger-meta">
                  <span>
                    {{ txn.paymentMethod }} · <code>{{ txn.gatewayPaymentId || txn.gatewayRef }}</code>
                    @if (txn.gatewayRefundId) {
                      <span> · Refund: <code>{{ txn.gatewayRefundId }}</code></span>
                    }
                  </span>
                  <span>{{ txn.createdAt | date:'d MMM, h:mm a' }}</span>
                </div>
              </article>
            }
          </div>
        }

        <!-- TAB 3: DRIVERS & PAYOUTS -->
        @if (tab() === 'drivers') {
          <div class="section-header compact">
            <h3>Driver Fleet &amp; Wallet Settlement</h3>
            <span class="pill-metric">{{ ov.drivers.length }} drivers</span>
          </div>
          <div id="admin-drivers-list" class="ledger-list">
            @for (d of ov.drivers; track d.userId) {
              <article class="ledger-card">
                <div class="ledger-top">
                  <div>
                    <strong>{{ d.name }}</strong>
                    <span class="muted-note"> · {{ d.vehicle }} ({{ d.plate }}) · UPI: {{ d.upiId }}</span>
                  </div>
                  <span class="status-badge" [class.paid]="d.accountStatus === 'Approved'" [class.refunded]="d.accountStatus === 'Suspended'">
                    {{ d.accountStatus }}
                  </span>
                </div>
                <div class="ledger-split">
                  <span>Wallet Balance: <strong [class.error-text]="d.walletBalance < 0">₹{{ d.walletBalance.toLocaleString('en-IN') }}</strong></span>
                  <span>Settled Total: <strong>₹{{ d.totalSettledPayouts.toLocaleString('en-IN') }}</strong></span>
                  <span>Trips Today: <strong>{{ d.tripsToday }}</strong> · {{ d.online ? 'Online' : 'Offline' }}</span>
                </div>
                <div class="inline-actions">
                  <button
                    type="button"
                    class="primary-btn compact-btn"
                    [disabled]="d.walletBalance <= 0"
                    (click)="settlePayout(d)"
                  >
                    Settle ₹{{ d.walletBalance > 0 ? d.walletBalance : 0 }} Payout
                  </button>
                  <button
                    type="button"
                    class="secondary-btn"
                    (click)="toggleDriverStatus(d)"
                  >
                    {{ d.accountStatus === 'Approved' ? 'Suspend Driver' : 'Approve Driver' }}
                  </button>
                </div>
              </article>
            }
          </div>

          @if (ov.payouts.length) {
            <div class="section-header compact">
              <h3>Settled Payouts History</h3>
            </div>
            <div class="ledger-list">
              @for (p of ov.payouts; track p.id) {
                <article class="ledger-card">
                  <div class="ledger-top">
                    <strong>{{ p.id }} · {{ p.driverName }} ({{ p.upiId }})</strong>
                    <strong class="positive-text">₹{{ p.amount.toLocaleString('en-IN') }}</strong>
                  </div>
                  <div class="ledger-meta">
                    <span>Settled by {{ p.settledBy }}</span>
                    <span>{{ p.createdAt | date:'d MMM, h:mm a' }}</span>
                  </div>
                </article>
              }
            </div>
          }
        }

        <!-- TAB 4: HELPLINE TICKETS -->
        @if (tab() === 'tickets') {
          <div class="section-header compact">
            <h3>Rider Helpline &amp; SOS Tickets</h3>
            <span class="pill-metric">{{ ov.tickets.length }} tickets</span>
          </div>
          <div id="admin-tickets-list" class="ledger-list">
            @for (t of ov.tickets; track t.id) {
              <article class="ledger-card">
                <div class="ledger-top">
                  <div>
                    <span class="txn-id">{{ t.id }}</span>
                    <span class="muted-note"> · {{ t.category }} · {{ t.riderName }} ({{ t.riderEmail }}){{ t.rideId ? ' · ' + t.rideId : '' }}</span>
                  </div>
                  <span
                    class="status-badge"
                    [class.urgent]="t.priority === 'Urgent' && t.status !== 'Resolved'"
                    [class.paid]="t.status === 'Resolved' || t.status === 'Refunded'"
                    [class.open]="t.status === 'Open' || t.status === 'In Review'"
                  >
                    {{ t.priority === 'Urgent' ? 'URGENT · ' : '' }}{{ t.status }}
                  </span>
                </div>
                <div class="ledger-route">{{ t.subject }}</div>
                <p class="muted-note">{{ t.description }}</p>

                <div class="ticket-resolve-row">
                  <input
                    type="text"
                    placeholder="Add Admin resolution note (sent live to Rider)..."
                    [ngModel]="getTicketNote(t)"
                    (ngModelChange)="ticketNotes[t.id] = $event"
                  />
                  <div class="inline-actions">
                    <button type="button" class="secondary-btn" (click)="resolveTicket(t, 'In Review')">In Review</button>
                    <button type="button" class="primary-btn compact-btn" (click)="resolveTicket(t, 'Resolved')">Resolve</button>
                  </div>
                </div>
              </article>
            }
          </div>
        }
      }
    </div>
  `,
})
export class AdminPageComponent implements OnInit, OnDestroy {
  private readonly api = inject(RideFlowApiService);
  private readonly realtime = inject(RideRealtimeService);
  private readonly state = inject(RideFlowStateService);
  private readonly subs = new Subscription();

  readonly Math = Math;
  readonly tab = signal<AdminTab>('overview');
  readonly overview = signal<AdminOverviewResponse | null>(null);
  readonly savingCommission = signal<boolean>(false);

  commissionInput = 18;
  ticketNotes: Record<string, string> = {};

  ngOnInit(): void {
    this.loadOverview();
    this.subs.add(this.realtime.transactionCreated$.subscribe(() => this.loadOverview()));
    this.subs.add(this.realtime.ticketUpdated$.subscribe(() => this.loadOverview()));
    this.subs.add(this.realtime.driverProfileUpdated$.subscribe(() => this.loadOverview()));
    this.subs.add(this.realtime.settingsUpdated$.subscribe(() => this.loadOverview()));
  }

  ngOnDestroy(): void {
    this.subs.unsubscribe();
  }

  loadOverview(): void {
    this.api.getAdminOverview().subscribe({
      next: (res) => {
        this.overview.set(res);
        this.commissionInput = res.settings.commissionPercent;
      },
      error: (err: HttpErrorResponse) => {
        this.state.showToast(err.error?.error ?? 'Failed to load Admin overview.');
      },
    });
  }

  saveCommission(): void {
    this.savingCommission.set(true);
    this.api.updateCommission(Number(this.commissionInput)).subscribe({
      next: (settings) => {
        this.savingCommission.set(false);
        this.state.showToast(`Platform commission updated to ${settings.commissionPercent}%`);
        this.loadOverview();
      },
      error: (err: HttpErrorResponse) => {
        this.savingCommission.set(false);
        this.state.showToast(err.error?.error ?? 'Commission must be between 1% and 50%.');
      },
    });
  }

  settlePayout(driver: DriverProfile): void {
    this.api.settleDriverPayout(driver.userId).subscribe({
      next: (res) => {
        this.state.showToast(`Settled ₹${res.payout.amount} to ${driver.name} (${res.payout.id})`);
        this.loadOverview();
      },
      error: (err: HttpErrorResponse) => {
        this.state.showToast(err.error?.error ?? 'Could not settle payout.');
      },
    });
  }

  refund(transactionId: string): void {
    this.api.refundTransaction(transactionId).subscribe({
      next: () => {
        this.state.showToast(`Transaction ${transactionId} refunded to rider.`);
        this.loadOverview();
      },
      error: (err: HttpErrorResponse) => {
        this.state.showToast(err.error?.error ?? 'Refund failed.');
      },
    });
  }

  toggleDriverStatus(driver: DriverProfile): void {
    const nextStatus = driver.accountStatus === 'Approved' ? 'Suspended' : 'Approved';
    this.api.updateDriverAccountStatus(driver.userId, nextStatus).subscribe({
      next: () => {
        this.state.showToast(`${driver.name} marked ${nextStatus}.`);
        this.loadOverview();
      },
    });
  }

  getTicketNote(ticket: SupportTicket): string {
    return this.ticketNotes[ticket.id] ?? ticket.adminNote ?? '';
  }

  resolveTicket(ticket: SupportTicket, status: string): void {
    const note = this.getTicketNote(ticket) || `Marked ${status} by Admin.`;
    this.api.updateTicket(ticket.id, status, note).subscribe({
      next: () => {
        this.state.showToast(`Ticket ${ticket.id} updated to ${status}.`);
        this.loadOverview();
      },
    });
  }
}
