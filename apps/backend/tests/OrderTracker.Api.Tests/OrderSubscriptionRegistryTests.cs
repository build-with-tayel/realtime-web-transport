using Microsoft.Extensions.Logging.Abstractions;
using OrderTracker.Models.Orders;
using OrderTracker.Models.Transport;
using OrderTracker.Services.Orders;
using OrderTracker.Services.Transport;

namespace OrderTracker.Api.Tests;

public sealed class OrderSubscriptionRegistryTests
{
    [Fact]
    public async Task PublishesOnlyToMatchingOrderAcrossTransports()
    {
        var registry = new OrderSubscriptionRegistry(NullLogger<OrderSubscriptionRegistry>.Instance);
        var store = new InMemoryOrderStore(registry);
        Order first = store.Create();
        Order second = store.Create();
        using var webTransport = registry.Subscribe(first.Id, TransportKind.WebTransport);
        using var fallback = registry.Subscribe(first.Id, TransportKind.WebSocketFallback);
        using var unrelated = registry.Subscribe(second.Id, TransportKind.WebSocketFallback);
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(5));

        Assert.True(store.TryAdvance(first.Id, out Order? updated, out bool changed));
        Assert.True(changed);
        Assert.Equal(updated, await webTransport.Reader.ReadAsync(timeout.Token));
        Assert.Equal(updated, await fallback.Reader.ReadAsync(timeout.Token));
        Assert.False(unrelated.Reader.TryRead(out _));

        Assert.Equal(2, registry.GetSubscriberCount(first.Id));
        webTransport.Dispose();
        webTransport.Dispose();
        Assert.Equal(1, registry.GetSubscriberCount(first.Id));
        fallback.Dispose();
        Assert.Equal(0, registry.GetSubscriberCount(first.Id));
        Assert.True(webTransport.Reader.Completion.IsCompleted);
        Assert.Equal(1, registry.GetSubscriberCount(second.Id));
    }

    [Fact]
    public async Task ConcurrentAdvancesPublishOrderedVersionsAndDeliveredIsStable()
    {
        var registry = new OrderSubscriptionRegistry(NullLogger<OrderSubscriptionRegistry>.Instance);
        var store = new InMemoryOrderStore(registry);
        Order order = store.Create();
        using var subscription = registry.Subscribe(order.Id, TransportKind.WebTransport);
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(5));

        await Task.WhenAll(Enumerable.Range(0, 12).Select(index => Task.Run(() => store.TryAdvance(order.Id, out _, out _))));

        for (long version = 1; version <= 3; version++)
        {
            Order update = await subscription.Reader.ReadAsync(timeout.Token);
            Assert.Equal(version, update.Version);
            Assert.Equal((OrderStatus)version, update.Status);
        }

        Assert.False(subscription.Reader.TryRead(out _));
        Assert.True(store.TryAdvance(order.Id, out Order? delivered, out bool changed));
        Assert.False(changed);
        Assert.Equal(OrderStatus.Delivered, delivered!.Status);
        Assert.Equal(3, delivered.Version);
        Assert.False(subscription.Reader.TryRead(out _));
    }
}
