using Microsoft.AspNetCore.SignalR;

namespace StockApi.Hubs;

public class StockHub : Hub
{
    private readonly StockApi.Services.ISequenceTracker _sequenceTracker;

    public StockHub(StockApi.Services.ISequenceTracker sequenceTracker)
    {
        _sequenceTracker = sequenceTracker;
    }

    public long GetCurrentSequence() => _sequenceTracker.Current;

    public Task SubscribeStore(string storeCode)
        => Groups.AddToGroupAsync(Context.ConnectionId, $"store:{storeCode}");

    public Task UnsubscribeStore(string storeCode)
        => Groups.RemoveFromGroupAsync(Context.ConnectionId, $"store:{storeCode}");
}
