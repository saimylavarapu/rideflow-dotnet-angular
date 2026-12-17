import { Component, OnDestroy, OnInit, inject, signal } from '@angular/core';
import { DatePipe } from '@angular/common';
import { FormsModule } from '@angular/forms';
import { RouterLink } from '@angular/router';
import { HttpErrorResponse } from '@angular/common/http';
import { Subscription } from 'rxjs';
import { HelplineInfoResponse, SupportTicket } from '../../models/rideflow.models';
import { AuthService } from '../../services/auth.service';
import { RideFlowApiService } from '../../services/rideflow-api.service';
import { RideRealtimeService } from '../../services/ride-realtime.service';
import { RideFlowStateService } from '../../services/rideflow-state.service';

@Component({
  selector: 'app-help-page',
  standalone: true,
  imports: [DatePipe, FormsModule, RouterLink],
  template: `
    <div id="help-view" class="page-stack">
      <div class="section-header">
        <h2>Rider Helpline &amp; Support</h2>
        <span class="pill-metric">24×7 Desk</span>
      </div>

      @if (helpline(); as h) {
        <div class="helpline-card">
          <div class="helpline-row">
            <div>
              <p class="eyebrow highlight">24×7 Rider Support Helpline</p>
              <strong class="helpline-phone">{{ h.helplinePhone }}</strong>
              <p class="muted-note">{{ h.supportEmail }}</p>
            </div>
            <span class="status-badge urgent">{{ h.emergencyNumber }}</span>
          </div>
        </div>
      }

      @if (auth.isAuthenticated()) {
        <div class="partner-card">
          <h3>Report a Ride or Payment Issue</h3>
          <form class="auth-form" (ngSubmit)="submitTicket()">
            <div class="form-group">
              <label for="ticket-ride">Related Ride (optional)</label>
              <select id="ticket-ride" name="rideId" [(ngModel)]="rideId">
                <option value="">General Inquiry / Account</option>
                @for (r of state.rides(); track r.id) {
                  <option [value]="r.id">{{ r.id }} · {{ r.pickupName }} → {{ r.dropoffName }} (₹{{ r.fare }})</option>
                }
              </select>
            </div>

            <div class="form-group">
              <label for="ticket-category">Issue Category</label>
              <select id="ticket-category" name="category" [(ngModel)]="category">
                <option value="Fare / Overcharge">Fare / Overcharge</option>
                <option value="Payment / Refund">Payment / UPI Refund</option>
                <option value="Lost Item">Lost Item in Vehicle</option>
                <option value="Driver Behavior">Driver Behavior</option>
                <option value="Safety / SOS">Safety / Emergency SOS</option>
              </select>
            </div>

            <div class="form-group">
              <label for="ticket-subject">Subject</label>
              <input
                id="ticket-subject"
                name="subject"
                type="text"
                required
                maxlength="140"
                placeholder="e.g., Charged twice via UPI for trip RF-8410"
                [(ngModel)]="subject"
              />
            </div>

            <div class="form-group">
              <label for="ticket-description">Describe your issue</label>
              <textarea
                id="ticket-description"
                name="description"
                rows="3"
                required
                maxlength="1200"
                placeholder="Share details so our support & Admin team can resolve or refund quickly..."
                [(ngModel)]="description"
              ></textarea>
            </div>

            @if (formError()) {
              <p class="inline-error" role="alert">{{ formError() }}</p>
            }

            <button id="btn-submit-ticket" type="submit" class="primary-btn" [disabled]="submitting()">
              {{ submitting() ? 'Submitting...' : 'Submit Support Ticket' }}
            </button>
          </form>
        </div>

        <div class="section-header compact">
          <h3>My Support Tickets</h3>
          <span class="pill-metric">{{ tickets().length }} tickets</span>
        </div>

        @if (!tickets().length) {
          <p class="muted-note">You have no support tickets yet.</p>
        } @else {
          <div id="my-tickets-list" class="ledger-list">
            @for (t of tickets(); track t.id) {
              <article class="ledger-card">
                <div class="ledger-top">
                  <div>
                    <span class="txn-id">{{ t.id }}</span>
                    <span class="muted-note"> · {{ t.category }}{{ t.rideId ? ' · ' + t.rideId : '' }}</span>
                  </div>
                  <span
                    class="status-badge"
                    [class.urgent]="t.priority === 'Urgent' && t.status === 'Open'"
                    [class.paid]="t.status === 'Resolved' || t.status === 'Refunded'"
                    [class.open]="t.status === 'Open' || t.status === 'In Review'"
                  >
                    {{ t.status }}
                  </span>
                </div>
                <div class="ledger-route">{{ t.subject }}</div>
                <p class="muted-note">{{ t.description }}</p>
                @if (t.adminNote) {
                  <div class="admin-reply-box">
                    <strong>Admin Resolution:</strong> {{ t.adminNote }}
                  </div>
                }
                <div class="ledger-meta">
                  <span>Priority: {{ t.priority }}</span>
                  <span>{{ t.createdAt | date:'d MMM, h:mm a' }}</span>
                </div>
              </article>
            }
          </div>
        }
      } @else {
        <div class="partner-card">
          <h3>Need to report an issue with a ride?</h3>
          <p class="muted-note">Sign in to raise a support ticket linked to your Ride ID and track Admin resolution &amp; refunds in real time.</p>
          <a routerLink="/login" [queryParams]="{ returnUrl: '/help' }" class="primary-btn link-block">Sign In to Raise Ticket</a>
        </div>
      }

      @if (helpline()?.faqs?.length) {
        <div class="section-header compact">
          <h3>Frequently Asked Questions</h3>
        </div>
        <div class="ledger-list">
          @for (faq of helpline()!.faqs; track faq.question) {
            <details class="faq-item">
              <summary>{{ faq.question }}</summary>
              <p class="muted-note">{{ faq.answer }}</p>
            </details>
          }
        </div>
      }
    </div>
  `,
})
export class HelpPageComponent implements OnInit, OnDestroy {
  readonly auth = inject(AuthService);
  readonly state = inject(RideFlowStateService);
  private readonly api = inject(RideFlowApiService);
  private readonly realtime = inject(RideRealtimeService);
  private readonly subs = new Subscription();

  readonly helpline = signal<HelplineInfoResponse | null>(null);
  readonly tickets = signal<SupportTicket[]>([]);
  readonly submitting = signal<boolean>(false);
  readonly formError = signal<string | null>(null);

  rideId = '';
  category = 'Fare / Overcharge';
  subject = '';
  description = '';

  ngOnInit(): void {
    this.api.getHelpline().subscribe({
      next: (info) => this.helpline.set(info),
    });

    if (this.auth.isAuthenticated()) {
      this.state.refreshRides();
      this.loadTickets();
    }

    this.subs.add(
      this.realtime.ticketUpdated$.subscribe(() => {
        if (this.auth.isAuthenticated()) this.loadTickets();
      })
    );
  }

  ngOnDestroy(): void {
    this.subs.unsubscribe();
  }

  loadTickets(): void {
    this.api.getMyTickets().subscribe({
      next: (list) => this.tickets.set(list),
    });
  }

  submitTicket(): void {
    if (this.subject.trim().length < 3 || this.description.trim().length < 5) {
      this.formError.set('Please enter a subject and a short description of your issue.');
      return;
    }

    this.submitting.set(true);
    this.formError.set(null);
    this.api
      .createTicket({
        rideId: this.rideId || null,
        category: this.category,
        subject: this.subject,
        description: this.description,
      })
      .subscribe({
        next: (created) => {
          this.submitting.set(false);
          this.subject = '';
          this.description = '';
          this.rideId = '';
          this.state.showToast(`Support ticket ${created.id} submitted!`);
          this.loadTickets();
        },
        error: (err: HttpErrorResponse) => {
          this.submitting.set(false);
          this.formError.set(err.error?.error ?? 'Could not submit ticket.');
        },
      });
  }
}
