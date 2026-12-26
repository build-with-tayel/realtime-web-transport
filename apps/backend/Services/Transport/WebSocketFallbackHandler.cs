using System.Net.WebSockets;
using OrderTracker.Contracts.Transport;
using OrderTracker.Models.Transport;

namespace OrderTracker.Services.Transport;

public sealed class WebSocketFallbackHandler(OrderStreamService streams)
{
    public async Task RunAsync(WebSocket socket, CancellationToken requestAborted)
    {
        using var lifetime = CancellationTokenSource.CreateLinkedTokenSource(requestAborted);
        using var handshake = CancellationTokenSource.CreateLinkedTokenSource(lifetime.Token);
        handshake.CancelAfter(TimeSpan.FromSeconds(10));
        Task? receiveTask = null;

        try
        {
            SubscribeMessage? subscription = await ReceiveSubscriptionAsync(socket, handshake.Token);
            if (socket.State != WebSocketState.Open)
            {
                return;
            }

            if (subscription is null)
            {
                await SendAsync(TransportMessages.InvalidSubscription(), lifetime.Token);
                return;
            }

            receiveTask = ObserveDisconnectAsync(socket, lifetime);
            await streams.StreamAsync(subscription, TransportKind.WebSocketFallback, SendAsync, lifetime.Token);
        }
        catch (OperationCanceledException) when (lifetime.IsCancellationRequested || handshake.IsCancellationRequested)
        {
            // Disconnect or subscription timeout.
        }
        catch (WebSocketException)
        {
            // A peer may close the socket while a status is being sent.
        }
        finally
        {
            if (socket.State is WebSocketState.Open or WebSocketState.CloseReceived)
            {
                using var closeTimeout = new CancellationTokenSource(TimeSpan.FromSeconds(2));
                try
                {
                    if (receiveTask is null)
                    {
                        await socket.CloseAsync(WebSocketCloseStatus.NormalClosure, "Subscription ended.", closeTimeout.Token);
                    }
                    else
                    {
                        await socket.CloseOutputAsync(WebSocketCloseStatus.NormalClosure, "Subscription ended.", closeTimeout.Token);
                        await receiveTask.WaitAsync(closeTimeout.Token);
                    }
                }
                catch (Exception error) when (error is WebSocketException or OperationCanceledException)
                {
                    // The close handshake is best-effort.
                }
            }

            lifetime.Cancel();
            if (receiveTask is not null)
            {
                await receiveTask;
            }
        }

        async Task SendAsync(object message, CancellationToken token)
        {
            await socket.SendAsync(TransportMessages.Serialize(message), WebSocketMessageType.Text, true, token);
        }
    }

    private static async Task<SubscribeMessage?> ReceiveSubscriptionAsync(WebSocket socket, CancellationToken token)
    {
        var buffer = new byte[TransportMessages.MaxSubscriptionBytes];
        int total = 0;

        while (total < buffer.Length)
        {
            var result = await socket.ReceiveAsync(buffer.AsMemory(total), token);
            if (result.MessageType != WebSocketMessageType.Text)
            {
                return null;
            }

            total += result.Count;
            if (result.EndOfMessage)
            {
                return TransportMessages.ParseSubscription(buffer.AsSpan(0, total));
            }
        }

        return null;
    }

    private static async Task ObserveDisconnectAsync(WebSocket socket, CancellationTokenSource lifetime)
    {
        try
        {
            var buffer = new byte[1];
            // One subscription per connection. Close or further inbound data ends it.
            await socket.ReceiveAsync(buffer.AsMemory(), lifetime.Token);
        }
        catch (Exception error) when (error is WebSocketException or OperationCanceledException)
        {
            // The socket or server ended the subscription.
        }
        finally
        {
            lifetime.Cancel();
        }
    }
}
