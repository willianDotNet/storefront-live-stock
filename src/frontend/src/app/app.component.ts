import { CommonModule } from '@angular/common';
import { Component, OnInit, inject } from '@angular/core';
import { ButtonModule } from 'primeng/button';
import { TabViewModule } from 'primeng/tabview';
import { TagModule } from 'primeng/tag';
import { StockAdminComponent } from './components/stock-admin/stock-admin.component';
import { StorefrontComponent } from './components/storefront/storefront.component';
import { RealtimeConnectionStatus } from './models/stock.models';
import { StockRealtimeService } from './services/stock-realtime.service';

@Component({
  selector: 'app-root',
  standalone: true,
  imports: [
    CommonModule,
    ButtonModule,
    TabViewModule,
    TagModule,
    StorefrontComponent,
    StockAdminComponent
  ],
  template: `
    <header class="topbar">
      <div class="topbar-inner">
        <div class="brand">
          <i class="pi pi-bolt"></i>
          <div>
            <strong>Loja Prisma</strong>
            <span>Vitrine & Estoque em Tempo Real</span>
          </div>
        </div>

        <div class="status-controls">
          <p-tag
            [value]="(connectionStatus$ | async) ?? 'Desconectado'"
            [severity]="statusSeverity((connectionStatus$ | async) ?? 'Desconectado')">
          </p-tag>
          <span class="seq-counter">Seq #{{ currentSequence$ | async }}</span>
          <p-button
            label="Ressincronizar"
            icon="pi pi-refresh"
            size="small"
            severity="secondary"
            [outlined]="true"
            (onClick)="manualResync()">
          </p-button>
        </div>
      </div>
    </header>

    <main class="page-shell">
      <p-tabView>
        <p-tabPanel header="Vitrine (Storefront)" leftIcon="pi pi-shopping-cart">
          <app-storefront></app-storefront>
        </p-tabPanel>
        <p-tabPanel header="Painel de Estoque (Lojas)" leftIcon="pi pi-box">
          <app-stock-admin></app-stock-admin>
        </p-tabPanel>
      </p-tabView>
    </main>
  `,
  styles: [`
    .topbar {
      background: #0f172a;
      color: #f8fafc;
      padding: 0.9rem 1.5rem;
      box-shadow: 0 2px 6px rgba(15, 23, 42, 0.18);
    }
    .topbar-inner {
      max-width: 1320px;
      margin: 0 auto;
      display: flex;
      justify-content: space-between;
      align-items: center;
      gap: 1rem;
      flex-wrap: wrap;
    }
    .brand {
      display: flex;
      align-items: center;
      gap: 0.75rem;
    }
    .brand i {
      font-size: 1.5rem;
      color: #818cf8;
    }
    .brand strong {
      display: block;
      font-size: 1.15rem;
    }
    .brand span {
      font-size: 0.8rem;
      color: #94a3b8;
    }
    .status-controls {
      display: flex;
      align-items: center;
      gap: 0.75rem;
    }
    .seq-counter {
      font-family: monospace;
      font-size: 0.85rem;
      background: #1e293b;
      padding: 0.25rem 0.6rem;
      border-radius: 6px;
      color: #cbd5e1;
    }
  `]
})
export class AppComponent implements OnInit {
  private readonly realtime = inject(StockRealtimeService);

  readonly connectionStatus$ = this.realtime.connectionStatus$;
  readonly currentSequence$ = this.realtime.currentSequence$;

  ngOnInit(): void {
    void this.realtime.start();
  }

  manualResync(): void {
    void this.realtime.resync();
  }

  statusSeverity(status: RealtimeConnectionStatus): 'success' | 'warning' | 'info' | 'danger' {
    switch (status) {
      case 'Conectado':
        return 'success';
      case 'Reconectando':
        return 'warning';
      case 'Ressincronizando':
        return 'info';
      default:
        return 'danger';
    }
  }
}
