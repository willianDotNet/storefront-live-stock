# Architecture — Loja Prisma (`storefront-live-stock`)

## Overview

The system connects **Loja Prisma**'s **Storefront** and **Store Inventory Panel** to a transactional .NET 10 API with real-time broadcasting via SignalR and persistence in PostgreSQL (with `InMemory` fallback for local development and tests).

```mermaid
flowchart LR
    subgraph BrowserA["Browser A (Customer / Storefront)"]
        SF["Angular Storefront\n(RxJS + Reactive Forms + PrimeNG)"]
    end

    subgraph BrowserB["Browser B (Operator / Store)"]
        ADM["Angular Admin Panel\n(p-table + SignalR Feed)"]
    end

    subgraph Backend["StockApi (.NET 10)"]
        CTRL["REST Controllers\n/api/stock/*"]
        HUB["SignalR Hub\n/hubs/stock"]
        SVC["StockService\n(Lock by SKU+Store + Sequence)"]
        EXP["ReservationExpirationService\n(TTL BackgroundService)"]
        OTEL["OpenTelemetry\n(Traces + Metrics)"]
    end

    DB[("PostgreSQL / EF Core\n(or InMemory)")]

    SF <-->|"REST + WebSocket (SignalR)"| CTRL
    SF <-->|"StockUpdated (seq #N)"| HUB
    ADM <-->|"REST + WebSocket (SignalR)"| CTRL
    ADM <-->|"StockUpdated (seq #N)"| HUB

    CTRL --> SVC
    EXP --> SVC
    SVC --> DB
    SVC --> HUB
    SVC --> OTEL
```

## Temporary Reservation, Concurrency, and Broadcast Flow

```mermaid
sequenceDiagram
    participant C1 as Customer 1 (Storefront)
    participant C2 as Customer 2 (Storefront)
    participant API as StockApi (StockService)
    participant DB as PostgreSQL / EF Core
    participant Hub as SignalR Hub (/hubs/stock)

    Note over API: Last available unit (Available = 1)
    par Concurrent requests
        C1->>API: POST /api/stock/reserve (qty=1)
        C2->>API: POST /api/stock/reserve (qty=1)
    end

    API->>API: Acquire lock for (StoreCode, Sku)
    API->>DB: Read balance + validate Available >= 1
    DB-->>API: Available = 1, Version = 1
    API->>DB: ReservedQuantity += 1, Version = 2 + StockEvent (Seq #10)
    API->>Hub: Broadcast StockUpdated (Seq #10, Available = 0)
    API-->>C1: 201 Created (ReservationId, TTL 120s)

    Note over API: Second request enters lock
    API->>DB: Read updated balance (Available = 0)
    API-->>C2: 409 Conflict (Insufficient stock — overselling prevented)

    Hub-->>C1: StockUpdated (Seq #10)
    Hub-->>C2: StockUpdated (Seq #10)
```

## Reconnection and Resynchronization Flow (Gap Detection)

```mermaid
flowchart TD
    EV["SignalR Event received (Seq = S)"] --> CHECK{"S == lastSeq + 1?"}
    CHECK -->|"Yes"| APPLY["Apply update to BehaviorSubject\nlastSeq = S"]
    CHECK -->|"S <= lastSeq"| IGNORE["Ignore duplicate event"]
    CHECK -->|"S > lastSeq + 1 (Gap detected)"| RESYNC["GET /api/stock/resync?sinceSequence=lastSeq"]
    RECONN["SignalR onreconnected()"] --> RESYNC
    RESYNC --> FULL{"fullSyncRequired?"}
    FULL -->|"Yes"| SNAP["Replace full snapshot\nlastSeq = currentSequence"]
    FULL -->|"No"| DELTA["Reapply missed events in order\nlastSeq = currentSequence"]
```
