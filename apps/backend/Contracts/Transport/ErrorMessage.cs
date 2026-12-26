namespace OrderTracker.Contracts.Transport;

public sealed record ErrorMessage(string Code, string Message)
{
    public const string MessageType = "error";

    public string Type { get; } = MessageType;
}
