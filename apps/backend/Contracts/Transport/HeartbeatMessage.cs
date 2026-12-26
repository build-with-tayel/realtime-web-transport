namespace OrderTracker.Contracts.Transport;

public sealed record HeartbeatMessage(string Type)
{
    public const string MessageType = "ping";
}
