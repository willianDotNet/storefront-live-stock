import { CommonModule, CurrencyPipe } from '@angular/common';
import { Component, OnDestroy, OnInit, inject } from '@angular/core';
import { FormBuilder, ReactiveFormsModule } from '@angular/forms';
import { combineLatest, map, startWith, Subscription } from 'rxjs';
import { MessageService } from 'primeng/api';
import { ButtonModule } from 'primeng/button';
import { CardModule } from 'primeng/card';
import { DropdownModule } from 'primeng/dropdown';
import { InputTextModule } from 'primeng/inputtext';
import { TagModule } from 'primeng/tag';
import { ToastModule } from 'primeng/toast';
import { ProductStockDto, ReservationDto } from '../../models/stock.models';
import { StockApiService } from '../../services/stock-api.service';
import { StockRealtimeService } from '../../services/stock-realtime.service';

@Component({
  selector: 'app-storefront',
  standalone: true,
  imports: [
    CommonModule,
    ReactiveFormsModule,
    CurrencyPipe,
    ButtonModule,
    CardModule,
    DropdownModule,
    InputTextModule,
    TagModule,
    ToastModule
  ],
  providers: [MessageService],
  template: `
    <p-toast></p-toast>

    <section class="filters-bar">
      <form [formGroup]="filterForm" class="filters-grid">
        <span class="p-input-icon-left">
          <i class="pi pi-search"></i>
          <input
            pInputText
            type="text"
            formControlName="search"
            placeholder="Buscar por produto ou SKU..."
            class="w-full" />
        </span>

        <p-dropdown
          formControlName="storeCode"
          [options]="storeOptions"
          optionLabel="label"
          optionValue="value"
          placeholder="Todas as lojas"
          [showClear]="true"
          styleClass="w-full">
        </p-dropdown>

        <p-dropdown
          formControlName="category"
          [options]="categoryOptions"
          optionLabel="label"
          optionValue="value"
          placeholder="Todas as categorias"
          [showClear]="true"
          styleClass="w-full">
        </p-dropdown>
      </form>
    </section>

    <section *ngIf="myReservations.length > 0" class="reservations-banner">
      <h3><i class="pi pi-clock"></i> Suas Reservas Temporárias (Sessão {{ sessionId }})</h3>
      <div class="reservation-chips">
        <div *ngFor="let r of myReservations" class="reservation-item">
          <div>
            <strong>{{ r.sku }}</strong> · {{ r.storeCode }} · {{ r.quantity }} un.
            <span class="countdown">Expira em {{ remainingSeconds(r.expiresAt) }}s</span>
          </div>
          <div class="reservation-actions">
            <p-button
              label="Confirmar Compra"
              icon="pi pi-check"
              size="small"
              severity="success"
              (onClick)="confirm(r)">
            </p-button>
            <p-button
              label="Cancelar"
              icon="pi pi-times"
              size="small"
              severity="secondary"
              [outlined]="true"
              (onClick)="release(r)">
            </p-button>
          </div>
        </div>
      </div>
    </section>

    <section class="products-grid">
      <div
        *ngFor="let item of (filteredStocks$ | async)"
        class="product-card"
        [class.flash-updated]="isHighlighted(item)">
        <div class="card-header">
          <span class="sku-badge">{{ item.sku }}</span>
          <p-tag
            [value]="availabilityLabel(item.availableQuantity)"
            [severity]="availabilitySeverity(item.availableQuantity)">
          </p-tag>
        </div>

        <h3 class="product-title">{{ item.productName }}</h3>
        <p class="store-meta">
          <i class="pi pi-map-marker"></i> {{ item.storeName }} ({{ item.category }})
        </p>

        <div class="price-row">
          <span class="price">{{ item.price | currency:'BRL':'symbol':'1.2-2' }}</span>
          <span class="version-pill">v{{ item.version }}</span>
        </div>

        <div class="stock-counters">
          <div>
            <small>Disponível</small>
            <strong>{{ item.availableQuantity }}</strong>
          </div>
          <div>
            <small>Reservado</small>
            <strong>{{ item.reservedQuantity }}</strong>
          </div>
          <div>
            <small>Físico</small>
            <strong>{{ item.physicalQuantity }}</strong>
          </div>
        </div>

        <p-button
          label="Reservar 1 unidade (2 min)"
          icon="pi pi-shopping-bag"
          styleClass="w-full"
          [disabled]="item.availableQuantity <= 0"
          (onClick)="reserveOne(item)">
        </p-button>
      </div>
    </section>
  `,
  styles: [`
    .filters-bar {
      background: #fff;
      padding: 1rem;
      border-radius: 10px;
      margin-bottom: 1.25rem;
      box-shadow: 0 1px 3px rgba(15, 23, 42, 0.08);
    }
    .filters-grid {
      display: grid;
      grid-template-columns: 2fr 1fr 1fr;
      gap: 0.75rem;
    }
    .w-full { width: 100%; }
    .reservations-banner {
      background: #eef2ff;
      border: 1px solid #c7d2fe;
      border-radius: 10px;
      padding: 1rem 1.25rem;
      margin-bottom: 1.25rem;
    }
    .reservations-banner h3 {
      margin: 0 0 0.75rem 0;
      font-size: 1rem;
      color: #312e81;
    }
    .reservation-chips {
      display: flex;
      flex-direction: column;
      gap: 0.5rem;
    }
    .reservation-item {
      display: flex;
      justify-content: space-between;
      align-items: center;
      background: #fff;
      padding: 0.6rem 0.9rem;
      border-radius: 8px;
      gap: 1rem;
      flex-wrap: wrap;
    }
    .countdown {
      margin-left: 0.75rem;
      font-size: 0.85rem;
      color: #4f46e5;
      font-weight: 600;
    }
    .reservation-actions {
      display: flex;
      gap: 0.5rem;
    }
    .products-grid {
      display: grid;
      grid-template-columns: repeat(auto-fill, minmax(290px, 1fr));
      gap: 1rem;
    }
    .product-card {
      background: #fff;
      border-radius: 12px;
      padding: 1.15rem;
      box-shadow: 0 1px 4px rgba(15, 23, 42, 0.08);
      display: flex;
      flex-direction: column;
      gap: 0.65rem;
      border: 1px solid #e2e8f0;
    }
    .card-header {
      display: flex;
      justify-content: space-between;
      align-items: center;
    }
    .sku-badge {
      font-family: monospace;
      font-size: 0.8rem;
      background: #f1f5f9;
      padding: 0.2rem 0.5rem;
      border-radius: 6px;
      color: #334155;
    }
    .product-title {
      margin: 0;
      font-size: 1.05rem;
      line-height: 1.3;
    }
    .store-meta {
      margin: 0;
      font-size: 0.85rem;
      color: #64748b;
    }
    .price-row {
      display: flex;
      justify-content: space-between;
      align-items: center;
    }
    .price {
      font-size: 1.25rem;
      font-weight: 700;
      color: #0f172a;
    }
    .version-pill {
      font-size: 0.75rem;
      color: #64748b;
      background: #f8fafc;
      padding: 0.15rem 0.45rem;
      border-radius: 4px;
      border: 1px solid #e2e8f0;
    }
    .stock-counters {
      display: grid;
      grid-template-columns: repeat(3, 1fr);
      background: #f8fafc;
      border-radius: 8px;
      padding: 0.5rem;
      text-align: center;
    }
    .stock-counters small {
      display: block;
      font-size: 0.72rem;
      color: #64748b;
    }
    .stock-counters strong {
      font-size: 1.05rem;
    }
    @media (max-width: 768px) {
      .filters-grid { grid-template-columns: 1fr; }
    }
  `]
})
export class StorefrontComponent implements OnInit, OnDestroy {
  private readonly fb = inject(FormBuilder);
  private readonly api = inject(StockApiService);
  private readonly realtime = inject(StockRealtimeService);
  private readonly messages = inject(MessageService);

  readonly sessionId = `web-${Math.random().toString(36).substring(2, 8)}`;

  readonly filterForm = this.fb.nonNullable.group({
    search: [''],
    storeCode: [''],
    category: ['']
  });

  storeOptions: { label: string; value: string }[] = [];
  categoryOptions: { label: string; value: string }[] = [];
  myReservations: ReservationDto[] = [];
  private highlightedKeys = new Set<string>();
  private nowMs = Date.now();
  private timer?: ReturnType<typeof setInterval>;
  private subs = new Subscription();

  readonly filteredStocks$ = combineLatest([
    this.realtime.stocks$,
    this.filterForm.valueChanges.pipe(startWith(this.filterForm.getRawValue()))
  ]).pipe(
    map(([stocks, filters]) => {
      const term = (filters.search ?? '').trim().toLowerCase();
      return stocks.filter((item) => {
        if (filters.storeCode && item.storeCode !== filters.storeCode) return false;
        if (filters.category && item.category !== filters.category) return false;
        if (
          term &&
          !item.productName.toLowerCase().includes(term) &&
          !item.sku.toLowerCase().includes(term)
        ) {
          return false;
        }
        return true;
      });
    })
  );

  ngOnInit(): void {
    this.subs.add(
      this.realtime.stores$.subscribe((stores) => {
        this.storeOptions = stores.map((s) => ({ label: s.name, value: s.code }));
      })
    );

    this.subs.add(
      this.realtime.stocks$.subscribe((stocks) => {
        const categories = Array.from(new Set(stocks.map((s) => s.category))).sort();
        this.categoryOptions = categories.map((c) => ({ label: c, value: c }));
      })
    );

    this.subs.add(
      this.realtime.recentlyUpdatedKeys$.subscribe((keys) => {
        this.highlightedKeys = keys;
      })
    );

    this.timer = setInterval(() => {
      this.nowMs = Date.now();
      this.myReservations = this.myReservations.filter(
        (r) => new Date(r.expiresAt).getTime() > this.nowMs
      );
    }, 1000);
  }

  isHighlighted(item: ProductStockDto): boolean {
    return this.highlightedKeys.has(`${item.storeCode}::${item.sku}`);
  }

  availabilityLabel(qty: number): string {
    if (qty <= 0) return 'Esgotado';
    if (qty <= 3) return 'Últimas unidades';
    return 'Disponível';
  }

  availabilitySeverity(qty: number): 'success' | 'warning' | 'danger' {
    if (qty <= 0) return 'danger';
    if (qty <= 3) return 'warning';
    return 'success';
  }

  remainingSeconds(expiresAt: string): number {
    return Math.max(0, Math.ceil((new Date(expiresAt).getTime() - this.nowMs) / 1000));
  }

  reserveOne(item: ProductStockDto): void {
    this.api
      .reserve({
        sku: item.sku,
        storeCode: item.storeCode,
        quantity: 1,
        customerSessionId: this.sessionId,
        ttlSeconds: 120
      })
      .subscribe({
        next: (reservation) => {
          this.myReservations = [reservation, ...this.myReservations];
          this.messages.add({
            severity: 'info',
            summary: 'Reserva criada',
            detail: `1x ${item.sku} reservado por 2 minutos.`
          });
        },
        error: (err) => {
          this.messages.add({
            severity: 'error',
            summary: 'Reserva recusada',
            detail: err?.error?.error ?? 'Estoque indisponível no momento.'
          });
        }
      });
  }

  confirm(reservation: ReservationDto): void {
    this.api.confirmReservation(reservation.id).subscribe({
      next: () => {
        this.myReservations = this.myReservations.filter((r) => r.id !== reservation.id);
        this.messages.add({
          severity: 'success',
          summary: 'Compra confirmada',
          detail: `Venda concluída para ${reservation.sku} (${reservation.storeCode}).`
        });
      },
      error: (err) => {
        this.messages.add({
          severity: 'warn',
          summary: 'Não foi possível confirmar',
          detail: err?.error?.error ?? 'Reserva expirada ou já processada.'
        });
      }
    });
  }

  release(reservation: ReservationDto): void {
    this.api.releaseReservation(reservation.id).subscribe({
      next: () => {
        this.myReservations = this.myReservations.filter((r) => r.id !== reservation.id);
        this.messages.add({
          severity: 'info',
          summary: 'Reserva liberada',
          detail: `Unidade devolvida ao estoque disponível.`
        });
      }
    });
  }

  ngOnDestroy(): void {
    if (this.timer) clearInterval(this.timer);
    this.subs.unsubscribe();
  }
}
