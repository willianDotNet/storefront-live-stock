using System.Collections.Concurrent;
using System.Diagnostics;
using Microsoft.AspNetCore.SignalR;
using Microsoft.EntityFrameworkCore;
using StockApi.Domain;
using StockApi.Hubs;
using StockApi.Infrastructure;

namespace StockApi.Services;

public interface ISequenceTracker
{
    long Current { get; }
    long Next();
    void EnsureAtLeast(long value);
}

public sealed class SequenceTracker : ISequenceTracker
{
    private long _current;

    public long Current => Interlocked.Read(ref _current);

    public long Next() => Interlocked.Increment(ref _current);

    public void EnsureAtLeast(long value)
    {
        while (true)
        {
            var current = Interlocked.Read(ref _current);
            if (value <= current) return;
            if (Interlocked.CompareExchange(ref _current, value, current) == current) return;
        }
    }
}

public sealed class StockLockRegistry
{
    private readonly ConcurrentDictionary<string, SemaphoreSlim> _locks = new(StringComparer.OrdinalIgnoreCase);

    public SemaphoreSlim GetLock(string storeCode, string sku)
    {
        var key = $"{storeCode}::{sku}";
        return _locks.GetOrAdd(key, _ => new SemaphoreSlim(1, 1));
    }
}

public interface IStockService
{
    Task<IReadOnlyList<StoreDto>> GetStoresAsync(CancellationToken ct = default);
    Task<IReadOnlyList<ProductStockDto>> GetStocksAsync(string? storeCode, string? search, string? category, CancellationToken ct = default);
    Task<IReadOnlyList<ReservationDto>> GetReservationsAsync(string? status, CancellationToken ct = default);
    Task<ResyncResponse> ResyncAsync(long sinceSequence, CancellationToken ct = default);
    Task<ReservationDto> ReserveAsync(ReserveStockRequest request, CancellationToken ct = default);
    Task<ReservationDto> ConfirmReservationAsync(Guid reservationId, CancellationToken ct = default);
    Task<ReservationDto> ReleaseReservationAsync(Guid reservationId, CancellationToken ct = default);
    Task<ProductStockDto> ReplenishAsync(ReplenishStockRequest request, CancellationToken ct = default);
    Task<int> ExpireOverdueReservationsAsync(CancellationToken ct = default);
}

public sealed class StockService : IStockService
{
    private const int DefaultReservationTtlSeconds = 120;

    private readonly StockDbContext _db;
    private readonly IHubContext<StockHub> _hub;
    private readonly ISequenceTracker _sequence;
    private readonly StockLockRegistry _lockRegistry;
    private readonly StockTelemetry _telemetry;
    private readonly TimeProvider _timeProvider;

    public StockService(
        StockDbContext db,
        IHubContext<StockHub> hub,
        ISequenceTracker sequence,
        StockLockRegistry lockRegistry,
        StockTelemetry telemetry,
        TimeProvider timeProvider)
    {
        _db = db;
        _hub = hub;
        _sequence = sequence;
        _lockRegistry = lockRegistry;
        _telemetry = telemetry;
        _timeProvider = timeProvider;
    }

    public async Task<IReadOnlyList<StoreDto>> GetStoresAsync(CancellationToken ct = default)
    {
        return await _db.Stores
            .AsNoTracking()
            .OrderBy(s => s.Name)
            .Select(s => new StoreDto(s.Code, s.Name, s.City))
            .ToListAsync(ct);
    }

    public async Task<IReadOnlyList<ProductStockDto>> GetStocksAsync(
        string? storeCode,
        string? search,
        string? category,
        CancellationToken ct = default)
    {
        var query = _db.ProductStocks.AsNoTracking().AsQueryable();

        if (!string.IsNullOrWhiteSpace(storeCode))
        {
            query = query.Where(p => p.StoreCode == storeCode);
        }

        if (!string.IsNullOrWhiteSpace(category))
        {
            query = query.Where(p => p.Category == category);
        }

        if (!string.IsNullOrWhiteSpace(search))
        {
            var term = search.Trim().ToLowerInvariant();
            query = query.Where(p =>
                p.Sku.ToLower().Contains(term) ||
                p.ProductName.ToLower().Contains(term));
        }

        var items = await query
            .OrderBy(p => p.ProductName)
            .ThenBy(p => p.StoreCode)
            .ToListAsync(ct);

        return items.Select(ToDto).ToList();
    }

    public async Task<IReadOnlyList<ReservationDto>> GetReservationsAsync(string? status, CancellationToken ct = default)
    {
        var query = _db.Reservations.AsNoTracking().AsQueryable();

        if (!string.IsNullOrWhiteSpace(status) && Enum.TryParse<ReservationStatus>(status, true, out var parsed))
        {
            query = query.Where(r => r.Status == parsed);
        }

        var list = await query
            .OrderByDescending(r => r.CreatedAt)
            .Take(100)
            .ToListAsync(ct);

        return list.Select(ToReservationDto).ToList();
    }

    public async Task<ResyncResponse> ResyncAsync(long sinceSequence, CancellationToken ct = default)
    {
        var currentSeq = _sequence.Current;

        if (sinceSequence <= 0)
        {
            var snapshot = await GetStocksAsync(null, null, null, ct);
            return new ResyncResponse(currentSeq, true, [], snapshot);
        }

        var hasAnyEvents = await _db.StockEvents.AsNoTracking().AnyAsync(ct);
        if (!hasAnyEvents)
        {
            return new ResyncResponse(currentSeq, false, [], []);
        }

        var earliestSeq = await _db.StockEvents.AsNoTracking().MinAsync(e => e.Sequence, ct);
        if (sinceSequence + 1 < earliestSeq)
        {
            var snapshot = await GetStocksAsync(null, null, null, ct);
            return new ResyncResponse(currentSeq, true, [], snapshot);
        }

        var missedEvents = await _db.StockEvents
            .AsNoTracking()
            .Where(e => e.Sequence > sinceSequence)
            .OrderBy(e => e.Sequence)
            .ToListAsync(ct);

        return new ResyncResponse(
            currentSeq,
            false,
            missedEvents.Select(ToEventDto).ToList(),
            []);
    }

    public async Task<ReservationDto> ReserveAsync(ReserveStockRequest request, CancellationToken ct = default)
    {
        if (request.Quantity <= 0)
            throw new ArgumentOutOfRangeException(nameof(request.Quantity), "Quantidade deve ser maior que zero.");

        using var activity = StockTelemetry.ActivitySource.StartActivity("ReserveStock");
        activity?.SetTag("stock.sku", request.Sku);
        activity?.SetTag("stock.store_code", request.StoreCode);
        activity?.SetTag("stock.quantity", request.Quantity);

        var gate = _lockRegistry.GetLock(request.StoreCode, request.Sku);
        await gate.WaitAsync(ct);
        try
        {
            var stock = await _db.ProductStocks
                .FirstOrDefaultAsync(p => p.StoreCode == request.StoreCode && p.Sku == request.Sku, ct)
                ?? throw new StockNotFoundException($"SKU {request.Sku} não encontrado na loja {request.StoreCode}.");

            if (stock.AvailableQuantity < request.Quantity)
            {
                _telemetry.OversellRejected.Add(1,
                    new KeyValuePair<string, object?>("sku", request.Sku),
                    new KeyValuePair<string, object?>("store", request.StoreCode));
                throw new InsufficientStockException(request.Sku, request.StoreCode, request.Quantity, stock.AvailableQuantity);
            }

            var now = _timeProvider.GetUtcNow();
            var ttl = request.TtlSeconds is > 0 ? request.TtlSeconds.Value : DefaultReservationTtlSeconds;

            stock.ReservedQuantity += request.Quantity;
            stock.Version++;
            stock.UpdatedAt = now;

            var reservation = new StockReservation
            {
                ProductStockId = stock.Id,
                Sku = stock.Sku,
                StoreCode = stock.StoreCode,
                Quantity = request.Quantity,
                CustomerSessionId = string.IsNullOrWhiteSpace(request.CustomerSessionId)
                    ? "anon"
                    : request.CustomerSessionId,
                Status = ReservationStatus.Active,
                CreatedAt = now,
                ExpiresAt = now.AddSeconds(ttl)
            };

            var ev = CreateEvent(
                StockEventType.StockReserved,
                stock,
                delta: -request.Quantity,
                now: now,
                reason: $"Reserva temporária ({ttl}s) sessão {reservation.CustomerSessionId}");

            _db.Reservations.Add(reservation);
            _db.StockEvents.Add(ev);
            await _db.SaveChangesAsync(ct);

            _telemetry.ReservationsCreated.Add(1,
                new KeyValuePair<string, object?>("sku", stock.Sku),
                new KeyValuePair<string, object?>("store", stock.StoreCode));

            await BroadcastAsync(ev, ct);
            return ToReservationDto(reservation);
        }
        finally
        {
            gate.Release();
        }
    }

    public async Task<ReservationDto> ConfirmReservationAsync(Guid reservationId, CancellationToken ct = default)
    {
        var lookup = await _db.Reservations.AsNoTracking().FirstOrDefaultAsync(r => r.Id == reservationId, ct)
            ?? throw new StockNotFoundException($"Reserva {reservationId} não encontrada.");

        var gate = _lockRegistry.GetLock(lookup.StoreCode, lookup.Sku);
        await gate.WaitAsync(ct);
        try
        {
            var reservation = await _db.Reservations.FirstOrDefaultAsync(r => r.Id == reservationId, ct)
                ?? throw new StockNotFoundException($"Reserva {reservationId} não encontrada.");

            if (reservation.Status != ReservationStatus.Active)
            {
                throw new InvalidReservationStateException($"Reserva {reservationId} está no estado {reservation.Status} e não pode ser confirmada.");
            }

            var stock = await _db.ProductStocks.FirstOrDefaultAsync(p => p.Id == reservation.ProductStockId, ct)
                ?? throw new StockNotFoundException($"Estoque para reserva {reservationId} não encontrado.");

            var now = _timeProvider.GetUtcNow();
            reservation.Status = ReservationStatus.Confirmed;

            stock.ReservedQuantity = Math.Max(0, stock.ReservedQuantity - reservation.Quantity);
            stock.PhysicalQuantity = Math.Max(0, stock.PhysicalQuantity - reservation.Quantity);
            stock.Version++;
            stock.UpdatedAt = now;

            var ev = CreateEvent(
                StockEventType.ReservationConfirmed,
                stock,
                delta: 0,
                now: now,
                reason: $"Venda confirmada ({reservation.Quantity} un.) sessão {reservation.CustomerSessionId}");

            _db.StockEvents.Add(ev);
            await _db.SaveChangesAsync(ct);

            _telemetry.ReservationsConfirmed.Add(1,
                new KeyValuePair<string, object?>("sku", stock.Sku),
                new KeyValuePair<string, object?>("store", stock.StoreCode));

            await BroadcastAsync(ev, ct);
            return ToReservationDto(reservation);
        }
        finally
        {
            gate.Release();
        }
    }

    public async Task<ReservationDto> ReleaseReservationAsync(Guid reservationId, CancellationToken ct = default)
    {
        var lookup = await _db.Reservations.AsNoTracking().FirstOrDefaultAsync(r => r.Id == reservationId, ct)
            ?? throw new StockNotFoundException($"Reserva {reservationId} não encontrada.");

        var gate = _lockRegistry.GetLock(lookup.StoreCode, lookup.Sku);
        await gate.WaitAsync(ct);
        try
        {
            var reservation = await _db.Reservations.FirstOrDefaultAsync(r => r.Id == reservationId, ct)
                ?? throw new StockNotFoundException($"Reserva {reservationId} não encontrada.");

            if (reservation.Status != ReservationStatus.Active)
            {
                throw new InvalidReservationStateException($"Reserva {reservationId} está no estado {reservation.Status} e não pode ser liberada.");
            }

            var stock = await _db.ProductStocks.FirstOrDefaultAsync(p => p.Id == reservation.ProductStockId, ct)
                ?? throw new StockNotFoundException($"Estoque para reserva {reservationId} não encontrado.");

            var now = _timeProvider.GetUtcNow();
            reservation.Status = ReservationStatus.Released;

            stock.ReservedQuantity = Math.Max(0, stock.ReservedQuantity - reservation.Quantity);
            stock.Version++;
            stock.UpdatedAt = now;

            var ev = CreateEvent(
                StockEventType.ReservationReleased,
                stock,
                delta: reservation.Quantity,
                now: now,
                reason: $"Reserva liberada ({reservation.Quantity} un.)");

            _db.StockEvents.Add(ev);
            await _db.SaveChangesAsync(ct);

            await BroadcastAsync(ev, ct);
            return ToReservationDto(reservation);
        }
        finally
        {
            gate.Release();
        }
    }

    public async Task<ProductStockDto> ReplenishAsync(ReplenishStockRequest request, CancellationToken ct = default)
    {
        if (request.Quantity == 0)
            throw new ArgumentOutOfRangeException(nameof(request.Quantity), "Quantidade de ajuste não pode ser zero.");

        var gate = _lockRegistry.GetLock(request.StoreCode, request.Sku);
        await gate.WaitAsync(ct);
        try
        {
            var stock = await _db.ProductStocks
                .FirstOrDefaultAsync(p => p.StoreCode == request.StoreCode && p.Sku == request.Sku, ct)
                ?? throw new StockNotFoundException($"SKU {request.Sku} não encontrado na loja {request.StoreCode}.");

            var newPhysical = stock.PhysicalQuantity + request.Quantity;
            if (newPhysical < stock.ReservedQuantity)
            {
                throw new InsufficientStockException(
                    request.Sku,
                    request.StoreCode,
                    Math.Abs(request.Quantity),
                    stock.AvailableQuantity);
            }

            var now = _timeProvider.GetUtcNow();
            stock.PhysicalQuantity = newPhysical;
            stock.Version++;
            stock.UpdatedAt = now;

            var ev = CreateEvent(
                StockEventType.StockReplenished,
                stock,
                delta: request.Quantity,
                now: now,
                reason: string.IsNullOrWhiteSpace(request.Reason)
                    ? (request.Quantity > 0 ? "Reposição manual no painel" : "Ajuste de inventário no painel")
                    : request.Reason);

            _db.StockEvents.Add(ev);
            await _db.SaveChangesAsync(ct);

            _telemetry.Replenishments.Add(1,
                new KeyValuePair<string, object?>("sku", stock.Sku),
                new KeyValuePair<string, object?>("store", stock.StoreCode));

            await BroadcastAsync(ev, ct);
            return ToDto(stock);
        }
        finally
        {
            gate.Release();
        }
    }

    public async Task<int> ExpireOverdueReservationsAsync(CancellationToken ct = default)
    {
        var now = _timeProvider.GetUtcNow();
        var overdueIds = await _db.Reservations
            .AsNoTracking()
            .Where(r => r.Status == ReservationStatus.Active && r.ExpiresAt <= now)
            .Select(r => new { r.Id, r.StoreCode, r.Sku })
            .ToListAsync(ct);

        var expiredCount = 0;

        foreach (var item in overdueIds)
        {
            var gate = _lockRegistry.GetLock(item.StoreCode, item.Sku);
            await gate.WaitAsync(ct);
            try
            {
                var reservation = await _db.Reservations.FirstOrDefaultAsync(r => r.Id == item.Id, ct);
                if (reservation is null || reservation.Status != ReservationStatus.Active || reservation.ExpiresAt > now)
                {
                    continue;
                }

                var stock = await _db.ProductStocks.FirstOrDefaultAsync(p => p.Id == reservation.ProductStockId, ct);
                if (stock is null) continue;

                reservation.Status = ReservationStatus.Expired;
                stock.ReservedQuantity = Math.Max(0, stock.ReservedQuantity - reservation.Quantity);
                stock.Version++;
                stock.UpdatedAt = now;

                var ev = CreateEvent(
                    StockEventType.ReservationExpired,
                    stock,
                    delta: reservation.Quantity,
                    now: now,
                    reason: $"Reserva expirada automaticamente ({reservation.Quantity} un.)");

                _db.StockEvents.Add(ev);
                await _db.SaveChangesAsync(ct);

                _telemetry.ReservationsExpired.Add(1,
                    new KeyValuePair<string, object?>("sku", stock.Sku),
                    new KeyValuePair<string, object?>("store", stock.StoreCode));

                await BroadcastAsync(ev, ct);
                expiredCount++;
            }
            finally
            {
                gate.Release();
            }
        }

        return expiredCount;
    }

    private StockEvent CreateEvent(
        StockEventType type,
        ProductStock stock,
        int delta,
        DateTimeOffset now,
        string reason)
    {
        return new StockEvent
        {
            Sequence = _sequence.Next(),
            EventType = type,
            Sku = stock.Sku,
            ProductName = stock.ProductName,
            StoreCode = stock.StoreCode,
            Delta = delta,
            PhysicalQuantity = stock.PhysicalQuantity,
            ReservedQuantity = stock.ReservedQuantity,
            AvailableQuantity = stock.AvailableQuantity,
            Version = stock.Version,
            OccurredAt = now,
            Reason = reason
        };
    }

    private async Task BroadcastAsync(StockEvent ev, CancellationToken ct)
    {
        var dto = ToEventDto(ev);
        await _hub.Clients.All.SendAsync("StockUpdated", dto, ct);
        _telemetry.SignalRBroadcasts.Add(1,
            new KeyValuePair<string, object?>("event_type", ev.EventType.ToString()));
    }

    private static ProductStockDto ToDto(ProductStock p) => new(
        p.Id,
        p.Sku,
        p.ProductName,
        p.Category,
        p.StoreCode,
        p.StoreName,
        p.Price,
        p.PhysicalQuantity,
        p.ReservedQuantity,
        p.AvailableQuantity,
        p.Version,
        p.UpdatedAt);

    private static ReservationDto ToReservationDto(StockReservation r) => new(
        r.Id,
        r.Sku,
        r.StoreCode,
        r.Quantity,
        r.CustomerSessionId,
        r.Status.ToString(),
        r.CreatedAt,
        r.ExpiresAt);

    private static StockUpdatedEventDto ToEventDto(StockEvent e) => new(
        e.Sequence,
        e.EventType.ToString(),
        e.Sku,
        e.ProductName,
        e.StoreCode,
        e.Delta,
        e.PhysicalQuantity,
        e.ReservedQuantity,
        e.AvailableQuantity,
        e.Version,
        e.OccurredAt,
        e.Reason);
}
