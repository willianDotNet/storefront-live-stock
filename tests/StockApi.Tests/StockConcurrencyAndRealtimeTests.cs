using System.Collections.Concurrent;
using System.Net;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.SignalR.Client;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using StockApi.Domain;
using StockApi.Services;
using Xunit;

namespace StockApi.Tests;

public sealed class MutableTimeProvider : TimeProvider
{
    private DateTimeOffset _utcNow = new(2026, 12, 7, 12, 0, 0, TimeSpan.Zero);

    public override DateTimeOffset GetUtcNow() => _utcNow;

    public void Advance(TimeSpan delta) => _utcNow = _utcNow.Add(delta);
}

public sealed class StockApiFactory : WebApplicationFactory<Program>
{
    private readonly string _dbName = $"TestStockDb_{Guid.NewGuid():N}";
    public MutableTimeProvider TimeProvider { get; } = new();

    protected override void ConfigureWebHost(Microsoft.AspNetCore.Hosting.IWebHostBuilder builder)
    {
        builder.ConfigureAppConfiguration((_, config) =>
        {
            config.AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["UseInMemoryDatabase"] = "true",
                ["InMemoryDatabaseName"] = _dbName
            });
        });

        builder.ConfigureServices(services =>
        {
            services.RemoveAll<TimeProvider>();
            services.AddSingleton<TimeProvider>(TimeProvider);
        });
    }
}

public class StockConcurrencyAndRealtimeTests
{
    [Fact]
    public async Task ConcurrentReservations_PreventOverselling_WhenRequestsExceedAvailableStock()
    {
        await using var factory = new StockApiFactory();
        using var client = factory.CreateClient();

        // PRISMA-PAULISTA / NB-PRISMA-14 starts with 3 units
        var tasks = Enumerable.Range(1, 10).Select(i =>
            client.PostAsJsonAsync("/api/stock/reserve", new ReserveStockRequest(
                Sku: "NB-PRISMA-14",
                StoreCode: "PRISMA-PAULISTA",
                Quantity: 1,
                CustomerSessionId: $"session-{i}")));

        var responses = await Task.WhenAll(tasks);

        var createdCount = responses.Count(r => r.StatusCode == HttpStatusCode.Created);
        var conflictCount = responses.Count(r => r.StatusCode == HttpStatusCode.Conflict);

        Assert.Equal(3, createdCount);
        Assert.Equal(7, conflictCount);

        var stocks = await client.GetFromJsonAsync<List<ProductStockDto>>("/api/stock?storeCode=PRISMA-PAULISTA&search=NB-PRISMA-14");
        Assert.NotNull(stocks);
        var item = Assert.Single(stocks);
        Assert.Equal(3, item.PhysicalQuantity);
        Assert.Equal(3, item.ReservedQuantity);
        Assert.Equal(0, item.AvailableQuantity);
    }

    [Fact]
    public async Task TemporaryReservation_WhenExpired_RestoresAvailableQuantity()
    {
        await using var factory = new StockApiFactory();
        using var client = factory.CreateClient();

        var reserveResponse = await client.PostAsJsonAsync("/api/stock/reserve", new ReserveStockRequest(
            Sku: "CAM-4K-STREAM",
            StoreCode: "PRISMA-PINHEIROS",
            Quantity: 2,
            CustomerSessionId: "ttl-session",
            TtlSeconds: 60));

        Assert.Equal(HttpStatusCode.Created, reserveResponse.StatusCode);

        var afterReserve = await client.GetFromJsonAsync<List<ProductStockDto>>("/api/stock?storeCode=PRISMA-PINHEIROS&search=CAM-4K-STREAM");
        var stockReserved = Assert.Single(afterReserve!);
        Assert.Equal(0, stockReserved.AvailableQuantity);
        Assert.Equal(2, stockReserved.ReservedQuantity);

        // Advance time past 60s TTL and trigger expiration sweep
        factory.TimeProvider.Advance(TimeSpan.FromSeconds(65));
        using (var scope = factory.Services.CreateScope())
        {
            var service = scope.ServiceProvider.GetRequiredService<IStockService>();
            var expiredCount = await service.ExpireOverdueReservationsAsync();
            Assert.Equal(1, expiredCount);
        }

        var afterExpire = await client.GetFromJsonAsync<List<ProductStockDto>>("/api/stock?storeCode=PRISMA-PINHEIROS&search=CAM-4K-STREAM");
        var stockRestored = Assert.Single(afterExpire!);
        Assert.Equal(2, stockRestored.AvailableQuantity);
        Assert.Equal(0, stockRestored.ReservedQuantity);
    }

    [Fact]
    public async Task TemporaryReservation_WhenReleased_RestoresAvailableQuantity()
    {
        await using var factory = new StockApiFactory();
        using var client = factory.CreateClient();

        var reserveResp = await client.PostAsJsonAsync("/api/stock/reserve", new ReserveStockRequest(
            Sku: "FONE-ANC-PRO",
            StoreCode: "PRISMA-PAULISTA",
            Quantity: 2,
            CustomerSessionId: "release-session"));

        reserveResp.EnsureSuccessStatusCode();
        var reservation = await reserveResp.Content.ReadFromJsonAsync<ReservationDto>();
        Assert.NotNull(reservation);

        var releaseResp = await client.PostAsync($"/api/stock/reservations/{reservation.Id}/release", null);
        releaseResp.EnsureSuccessStatusCode();
        var released = await releaseResp.Content.ReadFromJsonAsync<ReservationDto>();
        Assert.Equal("Released", released!.Status);

        var stocks = await client.GetFromJsonAsync<List<ProductStockDto>>("/api/stock?storeCode=PRISMA-PAULISTA&search=FONE-ANC-PRO");
        var item = Assert.Single(stocks!);
        Assert.Equal(4, item.AvailableQuantity);
        Assert.Equal(0, item.ReservedQuantity);
    }

    [Fact]
    public async Task ConfirmReservation_DecrementsPhysicalAndReservedQuantities()
    {
        await using var factory = new StockApiFactory();
        using var client = factory.CreateClient();

        var reserveResp = await client.PostAsJsonAsync("/api/stock/reserve", new ReserveStockRequest(
            Sku: "MON-PRISMA-27",
            StoreCode: "PRISMA-CENTRO",
            Quantity: 2,
            CustomerSessionId: "confirm-session"));

        reserveResp.EnsureSuccessStatusCode();
        var reservation = await reserveResp.Content.ReadFromJsonAsync<ReservationDto>();

        var confirmResp = await client.PostAsync($"/api/stock/reservations/{reservation!.Id}/confirm", null);
        confirmResp.EnsureSuccessStatusCode();
        var confirmed = await confirmResp.Content.ReadFromJsonAsync<ReservationDto>();
        Assert.Equal("Confirmed", confirmed!.Status);

        var stocks = await client.GetFromJsonAsync<List<ProductStockDto>>("/api/stock?storeCode=PRISMA-CENTRO&search=MON-PRISMA-27");
        var item = Assert.Single(stocks!);
        Assert.Equal(10, item.PhysicalQuantity);
        Assert.Equal(0, item.ReservedQuantity);
        Assert.Equal(10, item.AvailableQuantity);
    }

    [Fact]
    public async Task SignalR_BroadcastsStockUpdated_AndResyncReturnsMissedEvents()
    {
        await using var factory = new StockApiFactory();
        using var client = factory.CreateClient();

        var received = new ConcurrentQueue<StockUpdatedEventDto>();
        var signalReceived = new SemaphoreSlim(0);

        await using var hubConnection = new HubConnectionBuilder()
            .WithUrl(new Uri(factory.Server.BaseAddress, "/hubs/stock"), options =>
            {
                options.HttpMessageHandlerFactory = _ => factory.Server.CreateHandler();
            })
            .Build();

        hubConnection.On<StockUpdatedEventDto>("StockUpdated", ev =>
        {
            received.Enqueue(ev);
            signalReceived.Release();
        });

        await hubConnection.StartAsync();

        var replenishResp = await client.PostAsJsonAsync("/api/stock/replenish", new ReplenishStockRequest(
            Sku: "TEC-MEC-RGB",
            StoreCode: "PRISMA-CENTRO",
            Quantity: 5,
            Reason: "Entrega fornecedor"));
        replenishResp.EnsureSuccessStatusCode();

        var reserveResp = await client.PostAsJsonAsync("/api/stock/reserve", new ReserveStockRequest(
            Sku: "TEC-MEC-RGB",
            StoreCode: "PRISMA-CENTRO",
            Quantity: 1,
            CustomerSessionId: "rt-session"));
        reserveResp.EnsureSuccessStatusCode();

        Assert.True(await signalReceived.WaitAsync(TimeSpan.FromSeconds(5)));
        Assert.True(await signalReceived.WaitAsync(TimeSpan.FromSeconds(5)));

        var events = received.OrderBy(e => e.Sequence).ToList();
        Assert.Equal(2, events.Count);
        Assert.True(events[1].Sequence > events[0].Sequence);
        Assert.Equal("StockReplenished", events[0].EventType);
        Assert.Equal("StockReserved", events[1].EventType);

        // Resync from first event sequence should return only the second event
        var resyncDelta = await client.GetFromJsonAsync<ResyncResponse>($"/api/stock/resync?sinceSequence={events[0].Sequence}");
        Assert.NotNull(resyncDelta);
        Assert.False(resyncDelta.FullSyncRequired);
        var missed = Assert.Single(resyncDelta.Events);
        Assert.Equal(events[1].Sequence, missed.Sequence);

        // Resync from 0 should return full snapshot
        var resyncFull = await client.GetFromJsonAsync<ResyncResponse>("/api/stock/resync?sinceSequence=0");
        Assert.NotNull(resyncFull);
        Assert.True(resyncFull.FullSyncRequired);
        Assert.NotEmpty(resyncFull.Snapshot);
    }
}
