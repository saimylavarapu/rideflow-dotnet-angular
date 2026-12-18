import { Component, EventEmitter, Input, OnChanges, Output, inject, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { HttpErrorResponse } from '@angular/common/http';
import { RazorpayOrderResponse, RazorpayVerifyResponse } from '../../models/rideflow.models';
import { RideFlowApiService } from '../../services/rideflow-api.service';

declare global {
  interface Window {
    Razorpay?: new (options: Record<string, unknown>) => { open(): void };
  }
}

@Component({
  selector: 'app-razorpay-checkout-modal',
  standalone: true,
  imports: [FormsModule],
  template: `
    @if (order) {
      <div id="razorpay-modal" class="modal-backdrop" role="dialog" aria-modal="true" aria-labelledby="rzp-title">
        <div class="modal-card">
          <div class="section-header compact">
            <p class="eyebrow highlight">
              Razorpay {{ order.mode === 'live' ? 'Live Checkout' : 'HMAC Sandbox Checkout' }}
            </p>
            <button type="button" class="mini-btn" [disabled]="processing()" (click)="closed.emit()">Close</button>
          </div>

          <h2 id="rzp-title">Pay ₹{{ order.amountInr.toLocaleString('en-IN') }}</h2>
          <p class="muted-note">{{ order.description }}</p>

          <div class="receipt-breakdown">
            <div class="receipt-line">
              <span>Order ID</span>
              <code>{{ order.orderId }}</code>
            </div>
            <div class="receipt-line">
              <span>Amount (Paise)</span>
              <span>{{ order.amountPaise }} {{ order.currency }}</span>
            </div>
            <div class="receipt-line">
              <span>Customer</span>
              <span>{{ order.customerName }} ({{ order.customerEmail }})</span>
            </div>
          </div>

          @if (order.mode === 'sandbox') {
            <div class="form-group" style="margin: 12px 0;">
              <label for="rzp-upi-vpa">UPI ID (VPA) or Card Reference</label>
              <input
                id="rzp-upi-vpa"
                type="text"
                [(ngModel)]="upiVpa"
                placeholder="yourname@okaxis / 4111 •••• 1111"
              />
            </div>

            @if (errorMessage()) {
              <p id="rzp-error" class="inline-error" role="alert">{{ errorMessage() }}</p>
            }

            <div class="button-pair" style="margin-top: 12px;">
              <button
                id="btn-rzp-tamper"
                type="button"
                class="secondary-btn"
                [disabled]="processing()"
                (click)="submitSandbox(true)"
              >
                Test Bad Signature
              </button>
              <button
                id="btn-rzp-pay"
                type="button"
                class="primary-btn"
                [disabled]="processing()"
                (click)="submitSandbox(false)"
              >
                {{ processing() ? 'Verifying HMAC...' : 'Pay ₹' + order.amountInr + ' & Verify' }}
              </button>
            </div>
            <p class="muted-note" style="margin-top: 8px;">
              Sandbox uses real server-side <code>HMAC-SHA256</code> verification. Set <code>RAZORPAY_KEY_ID</code> &amp; <code>RAZORPAY_KEY_SECRET</code> to launch Razorpay Checkout.js live.
            </p>
          } @else {
            @if (errorMessage()) {
              <p id="rzp-error" class="inline-error" role="alert">{{ errorMessage() }}</p>
            }
            <button
              id="btn-rzp-live"
              type="button"
              class="primary-btn"
              [disabled]="processing()"
              (click)="openLiveCheckout()"
            >
              {{ processing() ? 'Opening Razorpay...' : 'Open Razorpay UPI / Card Popup' }}
            </button>
          }
        </div>
      </div>
    }
  `,
})
export class RazorpayCheckoutModalComponent implements OnChanges {
  private readonly api = inject(RideFlowApiService);

  @Input() order: RazorpayOrderResponse | null = null;
  @Output() closed = new EventEmitter<void>();
  @Output() verified = new EventEmitter<RazorpayVerifyResponse>();

  readonly processing = signal<boolean>(false);
  readonly errorMessage = signal<string | null>(null);
  upiVpa = 'priya.tuni@okaxis';

  ngOnChanges(): void {
    this.errorMessage.set(null);
    this.processing.set(false);
    if (this.order?.mode === 'live') {
      void this.openLiveCheckout();
    }
  }

  submitSandbox(tamperSignature: boolean): void {
    if (!this.order || !this.order.sandboxPaymentId || !this.order.sandboxSignature) return;

    this.processing.set(true);
    this.errorMessage.set(null);

    const signature = tamperSignature
      ? '000000000000000000000000000000000000000000000000000000000000dead'
      : this.order.sandboxSignature;

    this.api
      .verifyRazorpayPayment({
        rideId: this.order.rideId,
        orderId: this.order.orderId,
        paymentId: this.order.sandboxPaymentId,
        signature,
      })
      .subscribe({
        next: (res) => {
          this.processing.set(false);
          this.verified.emit(res);
        },
        error: (err: HttpErrorResponse) => {
          this.processing.set(false);
          this.errorMessage.set(err.error?.error ?? 'Razorpay signature verification failed.');
        },
      });
  }

  async openLiveCheckout(): Promise<void> {
    if (!this.order) return;
    this.processing.set(true);
    this.errorMessage.set(null);

    try {
      await this.ensureCheckoutScript();
      if (!window.Razorpay) {
        this.errorMessage.set('Could not load Razorpay Checkout.js script.');
        this.processing.set(false);
        return;
      }

      const currentOrder = this.order;
      const rzp = new window.Razorpay({
        key: currentOrder.keyId,
        amount: currentOrder.amountPaise,
        currency: currentOrder.currency,
        name: 'RideFlow Tuni',
        description: currentOrder.description,
        order_id: currentOrder.orderId,
        prefill: {
          name: currentOrder.customerName,
          email: currentOrder.customerEmail,
        },
        theme: { color: '#059669' },
        handler: (response: {
          razorpay_order_id: string;
          razorpay_payment_id: string;
          razorpay_signature: string;
        }) => {
          this.api
            .verifyRazorpayPayment({
              rideId: currentOrder.rideId,
              orderId: response.razorpay_order_id,
              paymentId: response.razorpay_payment_id,
              signature: response.razorpay_signature,
            })
            .subscribe({
              next: (res) => {
                this.processing.set(false);
                this.verified.emit(res);
              },
              error: (err: HttpErrorResponse) => {
                this.processing.set(false);
                this.errorMessage.set(err.error?.error ?? 'Server HMAC verification failed.');
              },
            });
        },
        modal: {
          ondismiss: () => {
            this.processing.set(false);
          },
        },
      });

      rzp.open();
    } catch {
      this.processing.set(false);
      this.errorMessage.set('Failed to initialize Razorpay Checkout.');
    }
  }

  private ensureCheckoutScript(): Promise<void> {
    if (window.Razorpay) return Promise.resolve();
    return new Promise((resolve, reject) => {
      const script = document.createElement('script');
      script.src = 'https://checkout.razorpay.com/v1/checkout.js';
      script.async = true;
      script.onload = () => resolve();
      script.onerror = () => reject(new Error('Razorpay script failed'));
      document.body.appendChild(script);
    });
  }
}
