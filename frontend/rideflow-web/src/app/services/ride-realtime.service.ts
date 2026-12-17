import { Injectable, OnDestroy, inject, signal } from '@angular/core';
import * as signalR from '@microsoft/signalr';
import { Subject } from 'rxjs';
import {
  CreateRideResponse,
  DriverProfile,
  PaymentTransaction,
  PlatformSetting,
  RideMutationResponse,
  SupportTicket,
} from '../models/rideflow.models';
import { AuthService } from './auth.service';

export type RealtimeStatus = 'connected' | 'connecting' | 'disconnected';

@Injectable({ providedIn: 'root' })
export class RideRealtimeService implements OnDestroy {
  private readonly auth = inject(AuthService);
  private hubConnection: signalR.HubConnection | null = null;

  readonly status = signal<RealtimeStatus>('disconnected');
  readonly rideCreated$ = new Subject<CreateRideResponse>();
  readonly rideUpdated$ = new Subject<RideMutationResponse>();
  readonly driverProfileUpdated$ = new Subject<DriverProfile>();
  readonly transactionCreated$ = new Subject<PaymentTransaction>();
  readonly ticketUpdated$ = new Subject<SupportTicket>();
  readonly settingsUpdated$ = new Subject<PlatformSetting>();

  start(): void {
    if (this.hubConnection) return;

    this.status.set('connecting');
    const connection = new signalR.HubConnectionBuilder()
      .withUrl('/hubs/rides', {
        accessTokenFactory: () => this.auth.getToken() ?? '',
      })
      .withAutomaticReconnect([0, 2000, 5000, 10000])
      .configureLogging(signalR.LogLevel.Warning)
      .build();

    connection.on('RideCreated', (payload: CreateRideResponse) => this.rideCreated$.next(payload));
    connection.on('RideUpdated', (payload: RideMutationResponse) => this.rideUpdated$.next(payload));
    connection.on('DriverProfileUpdated', (profile: DriverProfile) => this.driverProfileUpdated$.next(profile));
    connection.on('TransactionCreated', (txn: PaymentTransaction) => this.transactionCreated$.next(txn));
    connection.on('TicketUpdated', (ticket: SupportTicket) => this.ticketUpdated$.next(ticket));
    connection.on('PlatformSettingsUpdated', (settings: PlatformSetting) => this.settingsUpdated$.next(settings));

    connection.onreconnecting(() => this.status.set('connecting'));
    connection.onreconnected(() => this.status.set('connected'));
    connection.onclose(() => this.status.set('disconnected'));

    this.hubConnection = connection;

    connection
      .start()
      .then(() => this.status.set('connected'))
      .catch(() => this.status.set('disconnected'));
  }

  restart(): void {
    if (!this.hubConnection) {
      this.start();
      return;
    }
    const prev = this.hubConnection;
    this.hubConnection = null;
    prev.stop().finally(() => this.start());
  }

  ngOnDestroy(): void {
    this.hubConnection?.stop();
  }
}
