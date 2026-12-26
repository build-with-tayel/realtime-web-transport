namespace OrderTracker.Contracts.Transport;

public sealed record SubscribeMessage(string Type, string OrderId)
{
    public const string MessageType = "subscribe";
}
