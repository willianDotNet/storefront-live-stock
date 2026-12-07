using System.Diagnostics;
using System.Diagnostics.Metrics;

namespace StockApi.Services;

public sealed class StockTelemetry
{
    public const string ServiceName = "Storefront.LiveStock";

    public static readonly ActivitySource ActivitySource = new(ServiceName);
    public static readonly Meter Meter = new(ServiceName);

    public Counter<long> ReservationsCreated { get; } =
        Meter.CreateCounter<long>("stock.reservations.created", description: "Total temporary stock reservations created");

    public Counter<long> OversellRejected { get; } =
        Meter.CreateCounter<long>("stock.reservations.rejected_oversell", description: "Reservations rejected to prevent overselling");

    public Counter<long> ReservationsConfirmed { get; } =
        Meter.CreateCounter<long>("stock.reservations.confirmed", description: "Reservations confirmed as completed sales");

    public Counter<long> ReservationsExpired { get; } =
        Meter.CreateCounter<long>("stock.reservations.expired", description: "Temporary reservations expired and released");

    public Counter<long> Replenishments { get; } =
        Meter.CreateCounter<long>("stock.replenishments", description: "Stock replenishment operations");

    public Counter<long> SignalRBroadcasts { get; } =
        Meter.CreateCounter<long>("stock.signalr.broadcasts", description: "Real-time SignalR stock update broadcasts");
}
