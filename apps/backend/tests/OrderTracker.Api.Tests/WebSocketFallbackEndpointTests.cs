using System.Net.WebSockets;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using OrderTracker.Contracts.Transport;
using OrderTracker.Interfaces.Orders;
using OrderTracker.Models.Orders;
using OrderTracker.Services.Transport;

namespace OrderTracker.Api.Tests;

public sealed class WebSocketFallbackEndpointTests(WebApplicationFactory<Program> factory)
    : IClassFixture<WebApplicationFactory<Program>>
{
    private IOrderStore Store => factory.Services.GetRequiredService<IOrderStore>();
    private OrderSubscriptionRegistry Registry => factory.Services.GetRequiredService<OrderSubscriptionRegistry>();

    [Fact]
    public async Task FragmentedSubscriptionReceivesAllVersionsAndNormalClose()
    {
        Order order = Store.Create();
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        using WebSocket socket = await ConnectAsync(timeout.Token);
        using var http = factory.CreateClient();
        byte[] subscribe = TransportMessages.Serialize(new SubscribeMessage("subscribe", order.Id));

        await socket.SendAsync(subscribe.AsMemory(0, 8), WebSocketMessageType.Text, false, timeout.Token);
        await socket.SendAsync(subscribe.AsMemory(8), WebSocketMessageType.Text, true, timeout.Token);

        Assert.Equal(0, (await ReadMessageAsync(socket, timeout.Token)).GetProperty("version").GetInt64());
        Assert.Equal(1, Registry.GetSubscriberCount(order.Id));

        foreach (var status in new[] { "Preparing", "OnTheWay", "Delivered" })
        {
            using var response = await http.PostAsync($"/orders/{order.Id}/advance", null, timeout.Token);
            response.EnsureSuccessStatusCode();
            JsonElement update = await ReadMessageAsync(socket, timeout.Token);
            Assert.Equal("status", update.GetProperty("type").GetString());
            Assert.Equal(order.Id, update.GetProperty("orderId").GetString());
            Assert.Equal(status, update.GetProperty("status").GetString());
        }

        await ExpectNormalCloseAsync(socket, timeout.Token);
        Assert.Equal(0, Registry.GetSubscriberCount(order.Id));
    }

    [Fact]
    public async Task SeparateConnectionsReceiveOnlyTheirSubscribedOrder()
    {
        Order first = Store.Create();
        Order second = Store.Create();
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        using WebSocket firstSocket = await ConnectAsync(timeout.Token);
        using WebSocket secondSocket = await ConnectAsync(timeout.Token);

        await SubscribeAsync(firstSocket, first.Id, timeout.Token);
        await SubscribeAsync(secondSocket, second.Id, timeout.Token);
        Assert.Equal(first.Id, (await ReadMessageAsync(firstSocket, timeout.Token)).GetProperty("orderId").GetString());
        Assert.Equal(second.Id, (await ReadMessageAsync(secondSocket, timeout.Token)).GetProperty("orderId").GetString());

        Assert.True(Store.TryAdvance(second.Id, out _, out _));
        Assert.True(Store.TryAdvance(first.Id, out _, out _));

        JsonElement firstUpdate = await ReadMessageAsync(firstSocket, timeout.Token);
        JsonElement secondUpdate = await ReadMessageAsync(secondSocket, timeout.Token);
        Assert.Equal(first.Id, firstUpdate.GetProperty("orderId").GetString());
        Assert.Equal(second.Id, secondUpdate.GetProperty("orderId").GetString());
        Assert.Equal(1, firstUpdate.GetProperty("version").GetInt64());
        Assert.Equal(1, secondUpdate.GetProperty("version").GetInt64());

        await firstSocket.CloseAsync(WebSocketCloseStatus.NormalClosure, "Finished", timeout.Token);
        await secondSocket.CloseAsync(WebSocketCloseStatus.NormalClosure, "Finished", timeout.Token);
    }

    [Fact]
    public async Task DisconnectReleasesIdleSubscription()
    {
        Order order = Store.Create();
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        using WebSocket socket = await ConnectAsync(timeout.Token);

        await SubscribeAsync(socket, order.Id, timeout.Token);
        Assert.Equal(order.Id, (await ReadMessageAsync(socket, timeout.Token)).GetProperty("orderId").GetString());
        Assert.Equal(1, Registry.GetSubscriberCount(order.Id));

        await socket.CloseAsync(WebSocketCloseStatus.NormalClosure, "Cancelled", timeout.Token);
        while (Registry.GetSubscriberCount(order.Id) != 0)
        {
            await Task.Delay(10, timeout.Token);
        }

        Assert.Equal(0, Registry.GetSubscriberCount(order.Id));
    }

    [Fact]
    public async Task MissingOrderReturnsErrorAndReleasesSubscription()
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        using WebSocket socket = await ConnectAsync(timeout.Token);

        await SubscribeAsync(socket, "missing", timeout.Token);
        JsonElement error = await ReadMessageAsync(socket, timeout.Token);
        Assert.Equal("error", error.GetProperty("type").GetString());
        Assert.Equal("order_not_found", error.GetProperty("code").GetString());
        await ExpectNormalCloseAsync(socket, timeout.Token);
        Assert.Equal(0, Registry.GetSubscriberCount("missing"));
    }

    [Fact]
    public async Task InvalidMessageReturnsErrorAndCloses()
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        using WebSocket socket = await ConnectAsync(timeout.Token);

        await socket.SendAsync("""{"type":"invalid"}"""u8.ToArray().AsMemory(), WebSocketMessageType.Text, true, timeout.Token);
        JsonElement error = await ReadMessageAsync(socket, timeout.Token);
        Assert.Equal("invalid_subscription", error.GetProperty("code").GetString());
        await ExpectNormalCloseAsync(socket, timeout.Token);
    }

    private Task<WebSocket> ConnectAsync(CancellationToken token) =>
        factory.Server.CreateWebSocketClient().ConnectAsync(new Uri("ws://localhost/ws-fallback"), token);

    private static async Task SubscribeAsync(WebSocket socket, string orderId, CancellationToken token)
    {
        await socket.SendAsync(TransportMessages.Serialize(new SubscribeMessage("subscribe", orderId)).AsMemory(),
            WebSocketMessageType.Text, true, token);
    }

    private static async Task<JsonElement> ReadMessageAsync(WebSocket socket, CancellationToken token)
    {
        using var stream = new MemoryStream();
        var buffer = new byte[1024];
        WebSocketReceiveResult result;
        do
        {
            result = await socket.ReceiveAsync(new ArraySegment<byte>(buffer), token);
            Assert.Equal(WebSocketMessageType.Text, result.MessageType);
            stream.Write(buffer, 0, result.Count);
        } while (!result.EndOfMessage);

        using var document = JsonDocument.Parse(stream.ToArray());
        return document.RootElement.Clone();
    }

    private static async Task ExpectNormalCloseAsync(WebSocket socket, CancellationToken token)
    {
        var result = await socket.ReceiveAsync(new ArraySegment<byte>(new byte[1]), token);
        Assert.Equal(WebSocketMessageType.Close, result.MessageType);
        Assert.Equal(WebSocketCloseStatus.NormalClosure, result.CloseStatus);
        await socket.CloseOutputAsync(WebSocketCloseStatus.NormalClosure, "Acknowledged", token);
    }
}
