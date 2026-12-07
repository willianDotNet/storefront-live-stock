# Technical Trade-offs

| Decision | Considered Alternative | Why We Chose This Approach | When to Revisit |
| :--- | :--- | :--- | :--- |
| **SignalR + sequence-based `/resync`** | Periodic HTTP polling every 2s | Reduces traffic and perceived latency while maintaining deterministic recovery after WebSocket drops | If client volume requires multi-region fan-out (evaluate Redis Backplane or Azure SignalR) |
| **Lock per `(StoreCode, Sku)` + EF Core `Version`** | `DbUpdateConcurrencyException` only without in-memory lock | Works in both `InMemory` provider (tests and fast dev) and PostgreSQL, avoiding spurious failures during local spikes | When scaling horizontally to multiple pods (migrate to `SELECT ... FOR UPDATE` or PostgreSQL advisory locks) |
| **Temporary reservation with TTL in `BackgroundService`** | Immediate debit in cart without expiration | Prevents abandoned carts from locking inventory indefinitely | If there are millions of concurrent reservations (use delayed queue / Redis keyspace notifications) |
| **Angular Standalone + RxJS `BehaviorSubject`** | Full NgRx Store | Less boilerplate to clearly demonstrate reactive subscriptions, `combineLatest` filters, and stream reconciliation | When the domain grows into multiple independent modules with complex state |
