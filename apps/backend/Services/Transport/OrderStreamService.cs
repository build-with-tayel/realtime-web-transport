using OrderTracker.Contracts.Transport;
using OrderTracker.Interfaces.Orders;
using OrderTracker.Models.Orders;
using OrderTracker.Models.Transport;
using OrderTracker.Services.Observability;

namespace OrderTracker.Services.Transport;

public sealed class OrderStreamService(IOrderStore store, OrderSubscriptionRegistry registry)
{
    public async Task StreamAsync(
        SubscribeMessage request,
        TransportKind transport,
        Func<object, CancellationToken, Task> send,
        CancellationToken cancellationToken)
    {
        // Register before reading the snapshot so an advance cannot fall in between.
        using var subscription = registry.Subscribe(request.OrderId, transport);

        if (!store.TryGet(request.OrderId, out Order? current) || current is null)
        {
            await send(new ErrorMessage("order_not_found", "Order not found."), cancellationToken);
            return;
        }

        await send(TransportMessages.Snapshot(current), cancellationToken);
        TransportMetrics.SnapshotSent(transport);
        if (current.Status == OrderStatus.Delivered)
        {
            return;
        }

        await foreach (Order update in subscription.Reader.ReadAllAsync(cancellationToken))
        {
            if (update.Version <= current.Version)
            {
                continue;
            }

            await send(TransportMessages.Snapshot(update), cancellationToken);
            TransportMetrics.SnapshotSent(transport);
            current = update;

            if (current.Status == OrderStatus.Delivered)
            {
                return;
            }
        }
    }
}
