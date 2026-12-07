# Evolution Plan

## MVP (Delivered)
- Viewing balances by SKU and store in the storefront and admin panel.
- Simultaneous updates across multiple browsers via SignalR (`/hubs/stock`).

## Implemented Evolution
- **Temporary reservations (TTL):** reservations expire automatically via `ReservationExpirationService`, returning units to the available balance.
- **Overselling prevention:** atomicity per `(StoreCode, Sku)` + optimistic concurrency token (`Version`) returning `409 Conflict`.
- **Reconnection and resynchronization:** gap detection by `Sequence` and `GET /api/stock/resync?sinceSequence=N` endpoint.
- **Reactive filters:** search by product/SKU, store, and category with Reactive Forms + RxJS `combineLatest`.
- **Observability:** OpenTelemetry with custom traces and metrics (`stock.reservations.created`, `stock.reservations.rejected_oversell`, `stock.signalr.broadcasts`).

## Next Steps (Multi-Instance Scale)
1. Add a **Redis Backplane** to SignalR to synchronize broadcasts across multiple `StockApi` replicas.
2. Replace `EnsureCreatedAsync` with versioned **EF Core Migrations** for production environments.
3. Export OpenTelemetry metrics and traces via **OTLP** to Collector / Prometheus / Grafana.
4. Add JWT authentication separating customer (Storefront) and operator (Inventory Panel) roles.
