import { CommonModule, DatePipe } from '@angular/common';
import { Component, OnInit, inject } from '@angular/core';
import { FormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { MessageService } from 'primeng/api';
import { ButtonModule } from 'primeng/button';
import { DropdownModule } from 'primeng/dropdown';
import { InputNumberModule } from 'primeng/inputnumber';
import { InputTextModule } from 'primeng/inputtext';
import { TableModule } from 'primeng/table';
import { TagModule } from 'primeng/tag';
import { ToastModule } from 'primeng/toast';
import { StockApiService } from '../../services/stock-api.service';
import { StockRealtimeService } from '../../services/stock-realtime.service';

@Component({
  selector: 'app-stock-admin',
  standalone: true,
  imports: [
    CommonModule,
    ReactiveFormsModule,
    DatePipe,
    ButtonModule,
    DropdownModule,
    InputNumberModule,
    InputTextModule,
    TableModule,
    TagModule,
    ToastModule
  ],
  providers: [MessageService],
  template: `
    <p-toast></p-toast>

    <div class="admin-layout">
      <div class="admin-main">
        <section class="panel-card">
          <h3>Reposição / Ajuste de Estoque</h3>
          <form [formGroup]="replenishForm" (ngSubmit)="submitReplenish()" class="replenish-form">
            <p-dropdown
              formControlName="storeCode"
              [options]="storeOptions"
              optionLabel="label"
              optionValue="value"
              placeholder="Loja">
            </p-dropdown>

            <p-dropdown
              formControlName="sku"
              [options]="skuOptions"
              optionLabel="label"
              optionValue="value"
              placeholder="SKU">
            </p-dropdown>

            <p-inputNumber
              formControlName="quantity"
              [showButtons]="true"
              [min]="-50"
              [max]="500"
              placeholder="Qtd (+/-)">
            </p-inputNumber>

            <input
              pInputText
              type="text"
              formControlName="reason"
              placeholder="Motivo (ex.: Recebimento NF-1042)" />

            <p-button
              type="submit"
              label="Aplicar Ajuste"
              icon="pi pi-save"
              [disabled]="replenishForm.invalid">
            </p-button>
          </form>
        </section>

        <section class="panel-card">
          <h3>Saldos em Tempo Real por SKU e Loja</h3>
          <p-table
            [value]="(stocks$ | async) ?? []"
            styleClass="p-datatable-sm p-datatable-striped"
            [paginator]="false">
            <ng-template pTemplate="header">
              <tr>
                <th>SKU</th>
                <th>Produto</th>
                <th>Loja</th>
                <th>Físico</th>
                <th>Reservado</th>
                <th>Disponível</th>
                <th>Versão</th>
              </tr>
            </ng-template>
            <ng-template pTemplate="body" let-row>
              <tr>
                <td><code>{{ row.sku }}</code></td>
                <td>{{ row.productName }}</td>
                <td>{{ row.storeCode }}</td>
                <td>{{ row.physicalQuantity }}</td>
                <td>{{ row.reservedQuantity }}</td>
                <td>
                  <p-tag
                    [value]="row.availableQuantity.toString()"
                    [severity]="row.availableQuantity > 3 ? 'success' : row.availableQuantity > 0 ? 'warning' : 'danger'">
                  </p-tag>
                </td>
                <td>v{{ row.version }}</td>
              </tr>
            </ng-template>
          </p-table>
        </section>
      </div>

      <aside class="admin-feed panel-card">
        <h3>Feed de Eventos SignalR</h3>
        <div *ngIf="(events$ | async)?.length === 0" class="empty-feed">
          Aguardando mutações de estoque em tempo real...
        </div>
        <div *ngFor="let ev of (events$ | async)" class="event-row">
          <div class="event-top">
            <span class="seq-badge">#{{ ev.sequence }}</span>
            <strong>{{ ev.eventType }}</strong>
            <small>{{ ev.occurredAt | date:'HH:mm:ss' }}</small>
          </div>
          <div class="event-body">
            <code>{{ ev.sku }}</code> ({{ ev.storeCode }}) ·
            Disp: <strong>{{ ev.availableQuantity }}</strong> |
            Res: {{ ev.reservedQuantity }} |
            Fís: {{ ev.physicalQuantity }}
          </div>
          <div class="event-reason">{{ ev.reason }}</div>
        </div>
      </aside>
    </div>
  `,
  styles: [`
    .admin-layout {
      display: grid;
      grid-template-columns: 2fr 1fr;
      gap: 1.25rem;
      align-items: start;
    }
    .admin-main {
      display: flex;
      flex-direction: column;
      gap: 1.25rem;
    }
    .panel-card {
      background: #fff;
      border-radius: 12px;
      padding: 1.25rem;
      box-shadow: 0 1px 4px rgba(15, 23, 42, 0.08);
      border: 1px solid #e2e8f0;
    }
    .panel-card h3 {
      margin: 0 0 1rem 0;
      font-size: 1.05rem;
    }
    .replenish-form {
      display: grid;
      grid-template-columns: repeat(auto-fit, minmax(170px, 1fr));
      gap: 0.75rem;
      align-items: center;
    }
    .admin-feed {
      max-height: 680px;
      overflow-y: auto;
    }
    .empty-feed {
      color: #64748b;
      font-size: 0.9rem;
    }
    .event-row {
      border-bottom: 1px solid #f1f5f9;
      padding: 0.65rem 0;
      font-size: 0.85rem;
    }
    .event-top {
      display: flex;
      align-items: center;
      gap: 0.5rem;
      margin-bottom: 0.2rem;
    }
    .event-top small {
      margin-left: auto;
      color: #64748b;
    }
    .seq-badge {
      background: #eef2ff;
      color: #4338ca;
      font-weight: 700;
      padding: 0.1rem 0.4rem;
      border-radius: 4px;
      font-family: monospace;
    }
    .event-reason {
      color: #64748b;
      font-size: 0.78rem;
      margin-top: 0.15rem;
    }
    @media (max-width: 1024px) {
      .admin-layout { grid-template-columns: 1fr; }
    }
  `]
})
export class StockAdminComponent implements OnInit {
  private readonly fb = inject(FormBuilder);
  private readonly api = inject(StockApiService);
  private readonly realtime = inject(StockRealtimeService);
  private readonly messages = inject(MessageService);

  readonly stocks$ = this.realtime.stocks$;
  readonly events$ = this.realtime.events$;

  storeOptions: { label: string; value: string }[] = [];
  skuOptions: { label: string; value: string }[] = [];

  readonly replenishForm = this.fb.nonNullable.group({
    storeCode: ['PRISMA-CENTRO', Validators.required],
    sku: ['NB-PRISMA-14', Validators.required],
    quantity: [5, [Validators.required]],
    reason: ['Reposição de loja']
  });

  ngOnInit(): void {
    this.realtime.stores$.subscribe((stores) => {
      this.storeOptions = stores.map((s) => ({ label: `${s.name} (${s.code})`, value: s.code }));
    });

    this.realtime.stocks$.subscribe((stocks) => {
      const unique = Array.from(new Set(stocks.map((s) => s.sku))).sort();
      this.skuOptions = unique.map((sku) => ({ label: sku, value: sku }));
    });
  }

  submitReplenish(): void {
    if (this.replenishForm.invalid) return;
    const raw = this.replenishForm.getRawValue();
    this.api
      .replenish({
        storeCode: raw.storeCode,
        sku: raw.sku,
        quantity: raw.quantity,
        reason: raw.reason
      })
      .subscribe({
        next: (updated) => {
          this.messages.add({
            severity: 'success',
            summary: 'Estoque atualizado',
            detail: `${updated.sku} (${updated.storeCode}): ${updated.availableQuantity} disponíveis.`
          });
        },
        error: (err) => {
          this.messages.add({
            severity: 'error',
            summary: 'Erro no ajuste',
            detail: err?.error?.error ?? 'Não foi possível atualizar o estoque.'
          });
        }
      });
  }
}
