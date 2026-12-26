using System.Diagnostics.Metrics;
using OrderTracker.Models.Transport;

namespace OrderTracker.Services.Observability;

public static class TransportMetrics
{
    public const string MeterName = "OrderTracker.Transport";

    private static readonly Meter Meter = new(MeterName);
    private static readonly UpDownCounter<long> Active = Meter.CreateUpDownCounter<long>(
        "ordertracker.subscriptions.active", description: "Active order subscriptions by transport.");
    private static readonly Counter<long> Opened = Meter.CreateCounter<long>(
        "ordertracker.subscriptions.opened", description: "Order subscriptions opened by transport.");
    private static readonly Counter<long> Snapshots = Meter.CreateCounter<long>(
        "ordertracker.snapshots.sent", description: "Order snapshots successfully written by transport.");

    public static void SubscriptionOpened(TransportKind transport)
    {
        var tag = TransportTag(transport);
        Active.Add(1, tag);
        Opened.Add(1, tag);
    }

    public static void SubscriptionClosed(TransportKind transport) => Active.Add(-1, TransportTag(transport));

    public static void SnapshotSent(TransportKind transport) => Snapshots.Add(1, TransportTag(transport));

    private static KeyValuePair<string, object?> TransportTag(TransportKind transport) =>
        new("transport", transport == TransportKind.WebTransport ? "webtransport" : "websocket_fallback");
}
