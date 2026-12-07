# ADR 001: SignalR + Sequence Reconciliation and Server-Side Concurrency

- **Status:** Accepted
- **Date:** 2026-12-07
- **Context:** Loja Prisma needs to display updated balances across multiple browsers without page reloads, preventing two customers from reserving or purchasing the same last unit (overselling).

## Decision

1. **Server-side transactional validation as the source of truth:**
   - The UI disables buttons when `availableQuantity <= 0`, but that is purely visual convenience.
   - Every reservation goes through `StockService.ReserveAsync`, which serializes mutations per `(StoreCode, Sku)` via `StockLockRegistry` (`SemaphoreSlim`) and persists `Version` as an optimistic concurrency token (`IsConcurrencyToken()`) in EF Core / PostgreSQL.
   - Attempts exceeding available balance return `409 Conflict`.

2. **SignalR with monotonic sequence and `/resync` endpoint:**
   - Each mutation generates a `StockEvent` with a monotonic `Sequence` (`ISequenceTracker`).
   - The frontend tracks `currentSequence$`. When it detects a jump (`event.sequence > lastSeq + 1`) or upon reconnecting (`onreconnected`), it calls `GET /api/stock/resync?sinceSequence={lastSeq}` to recover only missed events (or a full snapshot if history is behind).

## Consequences

- **Positive:** Eliminates constant polling, ensures fast eventual consistency in the UI, and prevents overselling even under high concurrency.
- **Negative / Caveats:** Across multiple API replicas behind a load balancer, the local `StockLockRegistry` must be complemented by retrying on `DbUpdateConcurrencyException` or a distributed lock (e.g., Redis / PostgreSQL advisory lock) and a SignalR backplane (Redis).
