namespace StockApi.Domain;

public enum ReservationStatus
{
    Active = 0,
    Confirmed = 1,
    Released = 2,
    Expired = 3
}

public enum StockEventType
{
    StockReplenished = 0,
    StockReserved = 1,
    ReservationConfirmed = 2,
    ReservationReleased = 3,
    ReservationExpired = 4
}

public class Store
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string Code { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public string City { get; set; } = string.Empty;
}

public class ProductStock
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string Sku { get; set; } = string.Empty;
    public string ProductName { get; set; } = string.Empty;
    public string Category { get; set; } = string.Empty;
    public string StoreCode { get; set; } = string.Empty;
    public string StoreName { get; set; } = string.Empty;
    public decimal Price { get; set; }
    public int PhysicalQuantity { get; set; }
    public int ReservedQuantity { get; set; }

    public int AvailableQuantity => Math.Max(0, PhysicalQuantity - ReservedQuantity);

    /// <summary>
    /// Optimistic concurrency token incremented on every stock mutation.
    /// </summary>
    public long Version { get; set; } = 1;

    public DateTimeOffset UpdatedAt { get; set; } = DateTimeOffset.UtcNow;
}

public class StockReservation
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid ProductStockId { get; set; }
    public string Sku { get; set; } = string.Empty;
    public string StoreCode { get; set; } = string.Empty;
    public int Quantity { get; set; }
    public string CustomerSessionId { get; set; } = string.Empty;
    public ReservationStatus Status { get; set; } = ReservationStatus.Active;
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset ExpiresAt { get; set; }
}

public class StockEvent
{
    public long Sequence { get; set; }
    public StockEventType EventType { get; set; }
    public string Sku { get; set; } = string.Empty;
    public string ProductName { get; set; } = string.Empty;
    public string StoreCode { get; set; } = string.Empty;
    public int Delta { get; set; }
    public int PhysicalQuantity { get; set; }
    public int ReservedQuantity { get; set; }
    public int AvailableQuantity { get; set; }
    public long Version { get; set; }
    public DateTimeOffset OccurredAt { get; set; } = DateTimeOffset.UtcNow;
    public string Reason { get; set; } = string.Empty;
}
