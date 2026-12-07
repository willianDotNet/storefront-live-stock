import { Injectable, OnDestroy, inject } from '@angular/core';
import * as signalR from '@microsoft/signalr';
import { BehaviorSubject, firstValueFrom } from 'rxjs';
import {
  ProductStockDto,
  RealtimeConnectionStatus,
  StockUpdatedEvent,
  StoreDto
} from '../models/stock.models';
import { StockApiService } from './stock-api.service';

@Injectable({ providedIn: 'root' })
export class StockRealtimeService implements OnDestroy {
  private readonly api = inject(StockApiService);

  private hubConnection?: signalR.HubConnection;
  private isResyncing = false;

  readonly stores$ = new BehaviorSubject<StoreDto[]>([]);
  readonly stocks$ = new BehaviorSubject<ProductStockDto[]>([]);
  readonly events$ = new BehaviorSubject<StockUpdatedEvent[]>([]);
  readonly connectionStatus$ = new BehaviorSubject<RealtimeConnectionStatus>('Desconectado');
  readonly currentSequence$ = new BehaviorSubject<number>(0);
  readonly recentlyUpdatedKeys$ = new BehaviorSubject<Set<string>>(new Set());

  async start(): Promise<void> {
    await this.loadInitialState();

    this.hubConnection = new signalR.HubConnectionBuilder()
      .withUrl('/hubs/stock')
      .withAutomaticReconnect([0, 1000, 3000, 5000, 10000])
      .build();

    this.hubConnection.on('StockUpdated', (event: StockUpdatedEvent) => {
      void this.handleIncomingEvent(event);
    });

    this.hubConnection.onreconnecting(() => {
      this.connectionStatus$.next('Reconectando');
    });

    this.hubConnection.onreconnected(async () => {
      await this.resync();
      this.connectionStatus$.next('Conectado');
    });

    this.hubConnection.onclose(() => {
      this.connectionStatus$.next('Desconectado');
    });

    try {
      await this.hubConnection.start();
      this.connectionStatus$.next('Conectado');
    } catch {
      this.connectionStatus$.next('Desconectado');
    }
  }

  async loadInitialState(): Promise<void> {
    const [stores, resync] = await Promise.all([
      firstValueFrom(this.api.getStores()),
      firstValueFrom(this.api.resync(0))
    ]);
    this.stores$.next(stores);
    if (resync.snapshot.length > 0) {
      this.stocks$.next(resync.snapshot);
    }
    this.currentSequence$.next(resync.currentSequence);
  }

  async resync(): Promise<void> {
    if (this.isResyncing) return;
    this.isResyncing = true;
    this.connectionStatus$.next('Ressincronizando');

    try {
      const since = this.currentSequence$.value;
      const response = await firstValueFrom(this.api.resync(since));

      if (response.fullSyncRequired) {
        this.stocks$.next(response.snapshot);
      } else if (response.events.length > 0) {
        for (const ev of response.events) {
          this.applyEvent(ev);
        }
      }

      this.currentSequence$.next(response.currentSequence);
      this.connectionStatus$.next(
        this.hubConnection?.state === signalR.HubConnectionState.Connected
          ? 'Conectado'
          : 'Desconectado'
      );
    } finally {
      this.isResyncing = false;
    }
  }

  private async handleIncomingEvent(event: StockUpdatedEvent): Promise<void> {
    const lastSeq = this.currentSequence$.value;

    if (event.sequence <= lastSeq) {
      return;
    }

    if (lastSeq > 0 && event.sequence > lastSeq + 1) {
      await this.resync();
      return;
    }

    this.applyEvent(event);
    this.currentSequence$.next(event.sequence);
  }

  private applyEvent(event: StockUpdatedEvent): void {
    const current = this.stocks$.value;
    const updated = current.map((item) => {
      if (item.sku === event.sku && item.storeCode === event.storeCode) {
        return {
          ...item,
          physicalQuantity: event.physicalQuantity,
          reservedQuantity: event.reservedQuantity,
          availableQuantity: event.availableQuantity,
          version: event.version,
          updatedAt: event.occurredAt
        };
      }
      return item;
    });

    this.stocks$.next(updated);
    this.events$.next([event, ...this.events$.value].slice(0, 40));

    const key = `${event.storeCode}::${event.sku}`;
    const keys = new Set(this.recentlyUpdatedKeys$.value);
    keys.add(key);
    this.recentlyUpdatedKeys$.next(keys);
    setTimeout(() => {
      const next = new Set(this.recentlyUpdatedKeys$.value);
      next.delete(key);
      this.recentlyUpdatedKeys$.next(next);
    }, 1300);
  }

  ngOnDestroy(): void {
    void this.hubConnection?.stop();
  }
}
