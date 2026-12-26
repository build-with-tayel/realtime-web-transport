using System.Threading.Channels;
using OrderTracker.Models.Orders;
using OrderTracker.Models.Transport;
using OrderTracker.Services.Observability;

namespace OrderTracker.Services.Transport;

public sealed class OrderSubscriptionRegistry(ILogger<OrderSubscriptionRegistry> logger)
{
    private readonly object _gate = new();
    private readonly Dictionary<string, HashSet<Channel<Order>>> _subscribers = new();

    public OrderSubscription Subscribe(string orderId, TransportKind transport)
    {
        var channel = Channel.CreateBounded<Order>(new BoundedChannelOptions(64)
        {
            FullMode = BoundedChannelFullMode.DropOldest,
            SingleReader = true
        });

        lock (_gate)
        {
            if (!_subscribers.TryGetValue(orderId, out var subscribers))
            {
                subscribers = new HashSet<Channel<Order>>();
                _subscribers.Add(orderId, subscribers);
            }

            subscribers.Add(channel);
            TransportMetrics.SubscriptionOpened(transport);
            logger.LogInformation("{Transport} subscribed to {OrderId}. Subscribers: {Count}", transport, orderId, subscribers.Count);
        }

        return new OrderSubscription(channel.Reader, () => Unsubscribe(orderId, channel, transport));
    }

    public int GetSubscriberCount(string orderId)
    {
        lock (_gate)
        {
            return _subscribers.TryGetValue(orderId, out var subscribers) ? subscribers.Count : 0;
        }
    }

    public void Publish(Order order)
    {
        lock (_gate)
        {
            if (_subscribers.TryGetValue(order.Id, out var subscribers))
            {
                foreach (var channel in subscribers)
                {
                    channel.Writer.TryWrite(order);
                }
            }
        }
    }

    private void Unsubscribe(string orderId, Channel<Order> channel, TransportKind transport)
    {
        lock (_gate)
        {
            var subscribers = _subscribers[orderId];
            subscribers.Remove(channel);
            channel.Writer.TryComplete();
            TransportMetrics.SubscriptionClosed(transport);
            logger.LogInformation("{Transport} unsubscribed from {OrderId}. Subscribers: {Count}", transport, orderId, subscribers.Count);

            if (subscribers.Count == 0)
            {
                _subscribers.Remove(orderId);
            }
        }
    }
}
