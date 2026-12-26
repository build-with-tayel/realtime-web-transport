using System.Text.Json;
using System.Text.Json.Serialization;
using OrderTracker.Contracts.Transport;
using OrderTracker.Models.Orders;

namespace OrderTracker.Services.Transport;

public static class TransportMessages
{
    public const int MaxSubscriptionBytes = 4096;

    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() }
    };

    public static SubscribeMessage? ParseSubscription(ReadOnlySpan<byte> bytes)
    {
        try
        {
            var message = JsonSerializer.Deserialize<SubscribeMessage>(bytes, JsonOptions);
            return message is { Type: SubscribeMessage.MessageType } &&
                !string.IsNullOrWhiteSpace(message.OrderId) && message.OrderId.Length <= 64
                ? message
                : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    public static bool IsHeartbeat(ReadOnlySpan<byte> bytes)
    {
        try
        {
            return JsonSerializer.Deserialize<HeartbeatMessage>(bytes, JsonOptions) is
            { Type: HeartbeatMessage.MessageType };
        }
        catch (JsonException)
        {
            return false;
        }
    }

    public static byte[] Serialize(object message) => JsonSerializer.SerializeToUtf8Bytes(message, JsonOptions);

    public static OrderStatusMessage Snapshot(Order order) =>
        new(order.Id, order.Status, order.UpdatedAt, order.Version);

    public static ErrorMessage InvalidSubscription() =>
        new("invalid_subscription", "Send one subscribe message with an order ID.");
}
