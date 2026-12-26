using OrderTracker.Models.Orders;

namespace OrderTracker.Contracts.Transport;

public sealed record OrderStatusMessage(string OrderId, OrderStatus Status, DateTimeOffset UpdatedAt, long Version)
{
    public const string MessageType = "status";

    public string Type { get; } = MessageType;
}
