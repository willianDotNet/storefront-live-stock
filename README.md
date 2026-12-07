# Loja Prisma — `storefront-live-stock`

Real-time inventory dashboard for physical stores/branches and digital storefront (**Loja Prisma**). When a unit is reserved, sold, or replenished in any store (`PRISMA-CENTRO`, `PRISMA-PAULISTA`, `PRISMA-PINHEIROS`), the available balance and storefront state update instantly across all connected browsers without reloading the page.

> The relationship between sales and inventory balances makes concurrency, consistency, and real-time experience challenges visible. **UI updates do not replace transactional rules on the server.**

---

## How Each Technology Connects in the Project

- **C# & .NET 10 (`src/StockApi`):** Transactional REST API responsible for temporary reservation business rules (TTL), sales confirmation, replenishment, and overselling prevention using a lock per `(StoreCode, Sku)` and `409 Conflict` responses.
- **SignalR (`/hubs/stock`):** Reduces the need for constant polling by pushing `StockUpdated` events in real time to all connected clients, accompanied by a monotonic sequence number (`Sequence`) for gap detection and resynchronization (`GET /api/stock/resync?sinceSequence=N`) after disconnections.
- **PostgreSQL & Entity Framework Core:** Relational persistence with an optimistic concurrency token (`Version` via `IsConcurrencyToken()`) and automatic fallback to `InMemory` in local development and automated tests.
- **OpenTelemetry:** Instrumentation for traces and metrics (`stock.reservations.created`, `stock.reservations.rejected_oversell`, `stock.reservations.confirmed`, `stock.reservations.expired`, `stock.replenishments`, `stock.signalr.broadcasts`).
- **Angular 18, TypeScript, RxJS, Reactive Forms & PrimeNG (`src/frontend`):**
  - **RxJS (`StockRealtimeService`):** Makes the SignalR connection lifecycle, automatic reconnection, sequence gap detection, and reactive balance state (`BehaviorSubject` + `combineLatest`) observable.
  - **Reactive Forms:** Storefront filters (search by SKU/product, store, and category) and replenishment/adjustment form in the admin panel.
  - **PrimeNG:** Rich components (`p-table`, `p-tabView`, `p-tag`, `p-toast`, `p-dropdown`, `p-inputNumber`) for the storefront and inventory panel.

---

## Repository Structure

```text
storefront-live-stock/
├── src/
│   ├── StockApi/                 # .NET 10 Backend (REST + SignalR + EF Core + OpenTelemetry)
│   └── frontend/                 # Angular 18 + PrimeNG + RxJS + SignalR Client Frontend
├── tests/
│   └── StockApi.Tests/           # xUnit tests (concurrency, TTL, SignalR, resync)
├── docs/
│   ├── architecture.md           # Mermaid diagrams for architecture, concurrency, and resync
│   ├── adr/001-signalr-and-server-concurrency.md
│   ├── trade-offs.md
│   └── evolution.md
├── samples/
│   └── stock-seed.json           # Initial Loja Prisma store and SKU seed data
├── .github/workflows/ci.yml
├── docker-compose.yml
├── .env.example
└── README.md
```

---

## Step-by-Step Local Execution

### Option 1: Running Backend and Frontend locally (without Docker)

#### 1. Start the Backend (`StockApi`)
By default, `StockApi` uses an `InMemory` database and automatically loads `samples/stock-seed.json`.

```bash
cd src/StockApi
dotnet restore
dotnet run --urls http://localhost:5100
```

- Swagger: `http://localhost:5100/swagger`
- Healthcheck: `http://localhost:5100/health`
- SignalR Hub: `http://localhost:5100/hubs/stock`

#### 2. Start the Frontend (`Angular`)
In another terminal:

```bash
cd src/frontend
npm install
npm start
```

Open `http://localhost:4200`. `proxy.conf.json` redirects `/api` and `/hubs` to `http://localhost:5100`.

#### 3. Test simultaneous updates in two browsers
1. Open `http://localhost:4200` in **two different tabs or windows**.
2. In one tab, go to **Inventory Panel (Stores)** and perform a replenishment (or in the **Storefront**, click **Reserve 1 unit (2 min)**).
3. Observe the immediate balance update, `Seq #N` counter, and visual highlight in the other tab without reloading the page.

---

### Option 2: Running with Docker Compose (PostgreSQL + StockApi + Angular)

```bash
cp .env.example .env
docker compose up --build
```

- Frontend (Nginx): `http://localhost:4200`
- Backend API: `http://localhost:5100`
- PostgreSQL: `localhost:5432`

---

## Running Automated Tests

```bash
dotnet test storefront-live-stock.sln
```

The tests in `tests/StockApi.Tests/StockConcurrencyAndRealtimeTests.cs` validate:
- Overselling prevention under 10 concurrent reservations (`Task.WhenAll`) for a SKU with 3 units.
- Automatic expiration of temporary reservations after TTL and restoration of available balance.
- Manual release and reservation confirmation (physical and reserved balance updates).
- Real-time SignalR broadcast, monotonic `Sequence` increment, and recovery via `GET /api/stock/resync`.
