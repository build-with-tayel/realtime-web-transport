using System.Threading.Channels;
using OrderTracker.Models.Orders;

namespace OrderTracker.Models.Transport;

public sealed class OrderSubscription(ChannelReader<Order> reader, Action unsubscribe) : IDisposable
{
    private Action? _unsubscribe = unsubscribe;

    public ChannelReader<Order> Reader { get; } = reader;

    public void Dispose() => Interlocked.Exchange(ref _unsubscribe, null)?.Invoke();
}
