using System.Threading.Channels;
using Microsoft.Extensions.Logging.Abstractions;
using OrderTracker.Contracts.Transport;
using OrderTracker.Models.Orders;
using OrderTracker.Models.Transport;
using OrderTracker.Services.Orders;
using OrderTracker.Services.Transport;

namespace OrderTracker.Api.Tests;

public sealed class OrderStreamServiceTests
{
    [Theory]
    [InlineData(TransportKind.WebTransport)]
    [InlineData(TransportKind.WebSocketFallback)]
    public async Task SharedStreamSendsInitialSnapshotAndNewVersionsThenReleases(TransportKind transport)
    {
        var registry = new OrderSubscriptionRegistry(NullLogger<OrderSubscriptionRegistry>.Instance);
        var store = new InMemoryOrderStore(registry);
        var service = new OrderStreamService(store, registry);
        Order order = store.Create();
        var messages = Channel.CreateUnbounded<object>();
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(5));

        Task stream = service.StreamAsync(new SubscribeMessage("subscribe", order.Id), transport,
            (message, token) => messages.Writer.WriteAsync(message, token).AsTask(), timeout.Token);

        var initial = Assert.IsType<OrderStatusMessage>(await messages.Reader.ReadAsync(timeout.Token));
        Assert.Equal(0, initial.Version);
        Assert.Equal(1, registry.GetSubscriberCount(order.Id));

        for (long version = 1; version <= 3; version++)
        {
            Assert.True(store.TryAdvance(order.Id, out _, out bool changed));
            Assert.True(changed);
            var update = Assert.IsType<OrderStatusMessage>(await messages.Reader.ReadAsync(timeout.Token));
            Assert.Equal(order.Id, update.OrderId);
            Assert.Equal(version, update.Version);
            Assert.Equal((OrderStatus)version, update.Status);
        }

        await stream.WaitAsync(timeout.Token);
        Assert.Equal(0, registry.GetSubscriberCount(order.Id));
        Assert.False(messages.Reader.TryRead(out _));
    }

    [Theory]
    [InlineData(TransportKind.WebTransport)]
    [InlineData(TransportKind.WebSocketFallback)]
    public async Task CancelledSharedStreamReleasesSubscription(TransportKind transport)
    {
        var registry = new OrderSubscriptionRegistry(NullLogger<OrderSubscriptionRegistry>.Instance);
        var store = new InMemoryOrderStore(registry);
        var service = new OrderStreamService(store, registry);
        Order order = store.Create();
        var messages = Channel.CreateUnbounded<object>();
        using var cancellation = new CancellationTokenSource(TimeSpan.FromSeconds(5));

        Task stream = service.StreamAsync(new SubscribeMessage("subscribe", order.Id), transport,
            (message, token) => messages.Writer.WriteAsync(message, token).AsTask(), cancellation.Token);

        Assert.IsType<OrderStatusMessage>(await messages.Reader.ReadAsync(cancellation.Token));
        Assert.Equal(1, registry.GetSubscriberCount(order.Id));
        cancellation.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => stream);
        Assert.Equal(0, registry.GetSubscriberCount(order.Id));
    }
}
