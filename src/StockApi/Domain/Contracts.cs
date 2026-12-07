namespace StockApi.Domain;

public record StoreDto(string Code, string Name, string City);

public record ProductStockDto(
    Guid Id,
    string Sku,
    string ProductName,
    string Category,
    string StoreCode,
    string StoreName,
    decimal Price,
    int PhysicalQuantity,
    int ReservedQuantity,
    int AvailableQuantity,
    long Version,
    DateTimeOffset UpdatedAt);

public record ReservationDto(
    Guid Id,
    string Sku,
    string StoreCode,
    int Quantity,
    string CustomerSessionId,
    string Status,
    DateTimeOffset CreatedAt,
    DateTimeOffset ExpiresAt);

public record StockUpdatedEventDto(
    long Sequence,
    string EventType,
    string Sku,
    string ProductName,
    string StoreCode,
    int Delta,
    int PhysicalQuantity,
    int ReservedQuantity,
    int AvailableQuantity,
    long Version,
    DateTimeOffset OccurredAt,
    string Reason);

public record ReserveStockRequest(
    string Sku,
    string StoreCode,
    int Quantity,
    string CustomerSessionId,
    int? TtlSeconds = null);

public record ReplenishStockRequest(
    string Sku,
    string StoreCode,
    int Quantity,
    string? Reason = null);

public record ResyncResponse(
    long CurrentSequence,
    bool FullSyncRequired,
    IReadOnlyList<StockUpdatedEventDto> Events,
    IReadOnlyList<ProductStockDto> Snapshot);

public class InsufficientStockException : Exception
{
    public string Sku { get; }
    public string StoreCode { get; }
    public int Requested { get; }
    public int Available { get; }

    public InsufficientStockException(string sku, string storeCode, int requested, int available)
        : base($"Estoque insuficiente para {sku} na loja {storeCode}: solicitado {requested}, disponível {available}.")
    {
        Sku = sku;
        StoreCode = storeCode;
        Requested = requested;
        Available = available;
    }
}

public class StockNotFoundException : Exception
{
    public StockNotFoundException(string message) : base(message) { }
}

public class InvalidReservationStateException : Exception
{
    public InvalidReservationStateException(string message) : base(message) { }
}
