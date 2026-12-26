using System.Diagnostics.Metrics;
using Microsoft.Extensions.Logging.Abstractions;
using OrderTracker.Contracts.Transport;
using OrderTracker.Models.Transport;
using OrderTracker.Services.Observability;
using OrderTracker.Services.Orders;
using OrderTracker.Services.Transport;

namespace OrderTracker.Api.Tests;

public sealed class TransportMetricsTests
{
    [Theory]
    [InlineData(TransportKind.WebTransport, "webtransport")]
    [InlineData(TransportKind.WebSocketFallback, "websocket_fallback")]
    public async Task RecordsTransportTaggedSubscriptionAndSnapshotMetrics(TransportKind transport, string tag)
    {
        // A delivered snapshot completes synchronously. Restrict measurement
        // capture to this test thread so parallel endpoint tests remain isolated.
        int threadId = Environment.CurrentManagedThreadId;
        var measurements = new List<(string Name, long Value, string Transport)>();
        using var listener = new MeterListener();
        listener.InstrumentPublished = (instrument, meterListener) =>
        {
            if (instrument.Meter.Name == TransportMetrics.MeterName)
            {
                meterListener.EnableMeasurementEvents(instrument);
            }
        };
        listener.SetMeasurementEventCallback<long>((instrument, value, tags, _) =>
        {
            if (Environment.CurrentManagedThreadId != threadId)
            {
                return;
            }

            foreach (var pair in tags)
            {
                if (pair.Key == "transport" && pair.Value is string transportTag)
                {
                    measurements.Add((instrument.Name, value, transportTag));
                }
            }
        });
        listener.Start();

        var registry = new OrderSubscriptionRegistry(NullLogger<OrderSubscriptionRegistry>.Instance);
        var store = new InMemoryOrderStore(registry);
        var stream = new OrderStreamService(store, registry);
        var order = store.Create();
        for (int i = 0; i < 3; i++)
        {
            store.TryAdvance(order.Id, out _, out _);
        }

        await stream.StreamAsync(new SubscribeMessage("subscribe", order.Id), transport,
            (_, _) => Task.CompletedTask, CancellationToken.None);

        Assert.Contains(("ordertracker.subscriptions.opened", 1L, tag), measurements);
        Assert.Contains(("ordertracker.subscriptions.active", 1L, tag), measurements);
        Assert.Contains(("ordertracker.snapshots.sent", 1L, tag), measurements);
        Assert.Contains(("ordertracker.subscriptions.active", -1L, tag), measurements);
        Assert.Equal(0, registry.GetSubscriberCount(order.Id));
    }
}
