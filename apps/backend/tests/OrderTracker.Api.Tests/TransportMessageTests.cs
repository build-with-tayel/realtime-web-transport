using System.Text;
using System.Text.Json;
using OrderTracker.Contracts.Transport;
using OrderTracker.Models.Orders;
using OrderTracker.Services.Transport;

namespace OrderTracker.Api.Tests;

public sealed class TransportMessageTests
{
    [Fact]
    public void SubscribeMessageParsesOrderId()
    {
        var subscription = TransportMessages.ParseSubscription("""{"type":"subscribe","orderId":"ORD-0001"}"""u8);
        Assert.Equal(new SubscribeMessage("subscribe", "ORD-0001"), subscription);
    }

    [Theory]
    [InlineData("null")]
    [InlineData("[]")]
    [InlineData("{")]
    [InlineData("{\"type\":\"ping\",\"orderId\":\"ORD-0001\"}")]
    [InlineData("{\"type\":\"subscribe\"}")]
    [InlineData("{\"type\":\"subscribe\",\"orderId\":\" \"}")]
    [InlineData("{\"orderId\":\"ORD-0001\"}")]
    [InlineData("{\"type\":\"subscribe\",\"orderId\":42}")]
    public void InvalidSubscriptionsAreRejected(string json)
    {
        Assert.Null(TransportMessages.ParseSubscription(Encoding.UTF8.GetBytes(json)));
    }

    [Fact]
    public void OversizedOrderIdIsRejected()
    {
        byte[] payload = TransportMessages.Serialize(new SubscribeMessage("subscribe", new string('x', 65)));
        Assert.Null(TransportMessages.ParseSubscription(payload));
    }

    [Fact]
    public void SnapshotPreservesWireFieldsAndStringStatus()
    {
        var timestamp = new DateTimeOffset(2026, 12, 26, 12, 0, 0, TimeSpan.Zero);
        var order = new Order("ORD-0001", OrderStatus.OnTheWay, timestamp, 2);
        using var document = JsonDocument.Parse(TransportMessages.Serialize(TransportMessages.Snapshot(order)));
        JsonElement message = document.RootElement;

        Assert.Equal("status", message.GetProperty("type").GetString());
        Assert.Equal(order.Id, message.GetProperty("orderId").GetString());
        Assert.Equal("OnTheWay", message.GetProperty("status").GetString());
        Assert.Equal(timestamp, message.GetProperty("updatedAt").GetDateTimeOffset());
        Assert.Equal(2, message.GetProperty("version").GetInt64());
    }

    [Fact]
    public void ErrorMessageHasStableDiscriminatorAndCode()
    {
        using var document = JsonDocument.Parse(TransportMessages.Serialize(TransportMessages.InvalidSubscription()));
        Assert.Equal("error", document.RootElement.GetProperty("type").GetString());
        Assert.Equal("invalid_subscription", document.RootElement.GetProperty("code").GetString());
        Assert.False(string.IsNullOrWhiteSpace(document.RootElement.GetProperty("message").GetString()));
    }

    [Theory]
    [InlineData("{\"type\":\"ping\"}", true)]
    [InlineData("{\"type\":\"subscribe\"}", false)]
    [InlineData("null", false)]
    [InlineData("{", false)]
    public void HeartbeatValidation(string json, bool expected)
    {
        Assert.Equal(expected, TransportMessages.IsHeartbeat(Encoding.UTF8.GetBytes(json)));
    }
}
