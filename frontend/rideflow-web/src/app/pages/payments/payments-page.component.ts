import { Component, OnDestroy, OnInit, inject, signal } from '@angular/core';
import { DatePipe } from '@angular/common';
import { HttpErrorResponse } from '@angular/common/http';
import { Subscription } from 'rxjs';
import { MyPaymentsResponse } from '../../models/rideflow.models';
import { RideFlowApiService } from '../../services/rideflow-api.service';
import { RideRealtimeService } from '../../services/ride-realtime.service';
import { RideFlowStateService } from '../../services/rideflow-state.service';

@Component({
  selector: 'app-payments-page',
  standalone: true,
  imports: [DatePipe],
  template: `
    <div id="payments-view" class="page-stack">
      <div class="section-header">
        <h2>Payments &amp; Ledger</h2>
        @if (data(); as d) {
          <span class="pill-metric">{{ d.commissionPercent }}% Platform Fee</span>
        }
      </div>

      @if (data(); as d) {
        @if (d.role === 'Driver' && d.driverProfile; as dp) {
          <div class="wallet-hero-card">
            <div class="wallet-hero-top">
              <div>
                <p class="eyebrow highlight">Driver Payout Wallet</p>
                <strong id="payments-wallet-balance" class="hero-amount" [class.error-text]="dp.walletBalance < 0">
                  ₹{{ dp.walletBalance.toLocaleString('en-IN') }}
                </strong>
                <p class="muted-note">UPI: {{ dp.upiId }} · Settled lifetime: ₹{{ dp.totalSettledPayouts.toLocaleString('en-IN') }}</p>
              </div>
              <button
                id="btn-driver-withdraw"
                type="button"
                class="primary-btn compact-btn"
                [disabled]="dp.walletBalance <= 0 || withdrawing()"
                (click)="withdraw()"
              >
                {{ withdrawing() ? 'Transferring...' : 'Withdraw to UPI' }}
              </button>
            </div>
            <p class="muted-note">
              UPI/Card rides credit {{ 100 - d.commissionPercent }}% + 100% tips to your wallet. Cash rides debit {{ d.commissionPercent }}% platform commission.
            </p>
          </div>

          @if (d.payouts.length) {
            <div class="section-header compact">
              <h3>Bank / UPI Payouts</h3>
              <span class="muted-note">{{ d.payouts.length }} settled</span>
            </div>
            <div class="ledger-list">
              @for (p of d.payouts; track p.id) {
                <article class="ledger-card">
                  <div class="ledger-top">
                    <strong>{{ p.id }} · {{ p.upiId }}</strong>
                    <strong class="positive-text">₹{{ p.amount.toLocaleString('en-IN') }}</strong>
                  </div>
                  <div class="ledger-meta">
                    <span>{{ p.settledBy }} · {{ p.createdAt | date:'d MMM, h:mm a' }}</span>
                    <span class="status-badge paid">{{ p.status }}</span>
                  </div>
                </article>
              }
            </div>
          }
        } @else {
          <div class="wallet-hero-card">
            <p class="eyebrow">Total Paid (Excluding Refunds)</p>
            <strong class="hero-amount">₹{{ d.totalPaidByRider.toLocaleString('en-IN') }}</strong>
            <p class="muted-note">
              Online UPI &amp; Card payments settle into RideFlow's merchant account first, then split {{ d.commissionPercent }}% platform commission and {{ 100 - d.commissionPercent }}% driver payout (+ 100% tips).
            </p>
          </div>
        }

        <div class="section-header compact">
          <h3>Transaction History</h3>
          <span class="pill-metric">{{ d.transactions.length }} txns</span>
        </div>

        @if (!d.transactions.length) {
          <p class="muted-note">Complete a ride to generate your first payment transaction.</p>
        } @else {
          <div id="transactions-list" class="ledger-list">
            @for (txn of d.transactions; track txn.id) {
              <article class="ledger-card">
                <div class="ledger-top">
                  <div>
                    <span class="txn-id">{{ txn.id }}</span>
                    <span class="muted-note"> · {{ txn.rideId }}</span>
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
                    @if (txn.status === 'Pending Payment' && d.role !== 'Driver') {
                      <button
                        type="button"
                        class="mini-btn"
                        (click)="payWithRazorpay(txn.rideId)"
                      >
                        Pay ₹{{ txn.grossAmount + txn.tipAmount }} via Razorpay
                      </button>
                    }
                  </div>
                </div>
                <div class="ledger-route">{{ txn.routeLabel }}</div>
                <div class="ledger-split">
                  <span>Gross: <strong>₹{{ txn.grossAmount }}</strong>{{ txn.tipAmount > 0 ? ' + ₹' + txn.tipAmount + ' tip' : '' }}</span>
                  <span>Platform ({{ txn.commissionPercent }}%): <strong>₹{{ txn.platformCommission }}</strong></span>
                  <span>Driver: <strong>₹{{ txn.driverShare + txn.tipAmount }}</strong></span>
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
      }
    </div>
  `,
})
export class PaymentsPageComponent implements OnInit, OnDestroy {
  private readonly api = inject(RideFlowApiService);
  private readonly realtime = inject(RideRealtimeService);
  private readonly state = inject(RideFlowStateService);
  private readonly subs = new Subscription();

  readonly data = signal<MyPaymentsResponse | null>(null);
  readonly withdrawing = signal<boolean>(false);

  ngOnInit(): void {
    this.load();
    this.subs.add(this.realtime.transactionCreated$.subscribe(() => this.load()));
    this.subs.add(this.realtime.driverProfileUpdated$.subscribe(() => this.load()));
  }

  ngOnDestroy(): void {
    this.subs.unsubscribe();
  }

  load(): void {
    this.api.getMyPayments().subscribe({
      next: (res) => this.data.set(res),
      error: () => this.state.showToast('Unable to load payment transactions.'),
    });
  }

  payWithRazorpay(rideId: string): void {
    this.state.startRazorpayCheckout(rideId);
  }

  withdraw(): void {
    this.withdrawing.set(true);
    this.api.withdrawDriverWallet().subscribe({
      next: (res) => {
        this.withdrawing.set(false);
        this.state.driverProfile.set(res.driverProfile);
        this.state.showToast(`₹${res.payout.amount} settled to ${res.payout.upiId} (${res.payout.id})`);
        this.load();
      },
      error: (err: HttpErrorResponse) => {
        this.withdrawing.set(false);
        this.state.showToast(err.error?.error ?? 'Withdrawal failed.');
      },
    });
  }
}
