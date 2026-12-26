using System.Buffers;
using System.IO.Pipelines;
using Microsoft.AspNetCore.Http.Features;
using OrderTracker.Contracts.Transport;
using OrderTracker.Models.Transport;

namespace OrderTracker.Services.Transport;

#pragma warning disable CA2252 // Experimental WebTransport is enabled only for the local development listener.
public sealed class WebTransportConnectionHandler(OrderStreamService streams, ILogger<WebTransportConnectionHandler> logger)
{
    public async Task RunAsync(IHttpWebTransportFeature feature, CancellationToken requestAborted)
    {
        using var handshake = CancellationTokenSource.CreateLinkedTokenSource(requestAborted);
        handshake.CancelAfter(TimeSpan.FromSeconds(10));

        try
        {
            var session = await feature.AcceptAsync(handshake.Token);
            await using var incoming = await session.AcceptStreamAsync(handshake.Token);
            if (incoming is null)
            {
                return;
            }

            byte[]? line = await ReadLineAsync(incoming.Transport.Input, handshake.Token);
            SubscribeMessage? subscription = line is null ? null : TransportMessages.ParseSubscription(line);
            await using var outgoing = await session.OpenUnidirectionalStreamAsync(handshake.Token);
            if (outgoing is null)
            {
                return;
            }

            using var lifetime = CancellationTokenSource.CreateLinkedTokenSource(
                requestAborted, incoming.ConnectionClosed);
            Task disconnect = ObserveDisconnectAsync(incoming.Transport.Input, lifetime);
            try
            {
                if (subscription is null)
                {
                    await SendAsync(TransportMessages.InvalidSubscription(), lifetime.Token);
                }
                else
                {
                    await streams.StreamAsync(subscription, TransportKind.WebTransport, SendAsync, lifetime.Token);
                }
            }
            finally
            {
                try
                {
                    await outgoing.Transport.Output.CompleteAsync();
                    if (!lifetime.IsCancellationRequested)
                    {
                        // Give the browser time to consume the FIN and close its
                        // subscribe stream before Kestrel tears down the session.
                        try
                        {
                            await disconnect.WaitAsync(TimeSpan.FromSeconds(3));
                        }
                        catch (TimeoutException)
                        {
                            // The final snapshot has been flushed; bound teardown.
                        }
                    }
                }
                finally
                {
                    lifetime.Cancel();
                    await disconnect;
                }
            }

            async Task SendAsync(object message, CancellationToken token)
            {
                byte[] json = TransportMessages.Serialize(message);
                var writer = outgoing.Transport.Output;
                writer.Write(json);
                writer.Write("\n"u8);
                FlushResult result = await writer.FlushAsync(token);
                if (result.IsCanceled || result.IsCompleted)
                {
                    throw new IOException("WebTransport output stream closed.");
                }
            }
        }
        catch (OperationCanceledException)
        {
            logger.LogDebug("WebTransport session cancelled or timed out.");
        }
        catch (IOException exception)
        {
            logger.LogDebug(exception, "WebTransport stream closed.");
        }
    }

    private async Task ObserveDisconnectAsync(PipeReader reader, CancellationTokenSource lifetime)
    {
        using var heartbeatTimeout = CancellationTokenSource.CreateLinkedTokenSource(lifetime.Token);
        try
        {
            // Some experimental WebTransport implementations do not report a
            // session close immediately. Bound idle subscriptions with a heartbeat.
            while (!lifetime.IsCancellationRequested)
            {
                heartbeatTimeout.CancelAfter(TimeSpan.FromSeconds(15));
                byte[]? message = await ReadLineAsync(reader, heartbeatTimeout.Token);
                if (message is null || !TransportMessages.IsHeartbeat(message))
                {
                    break;
                }
            }
        }
        catch (OperationCanceledException) when (heartbeatTimeout.IsCancellationRequested)
        {
            if (!lifetime.IsCancellationRequested)
            {
                logger.LogInformation("WebTransport heartbeat timed out.");
            }
        }
        catch (Exception exception) when (exception is IOException or InvalidOperationException)
        {
            // Kestrel may complete or dispose the underlying pipe on peer close.
        }
        finally
        {
            lifetime.Cancel();
        }
    }

    private static async Task<byte[]?> ReadLineAsync(PipeReader reader, CancellationToken token)
    {
        while (true)
        {
            ReadResult result = await reader.ReadAsync(token);
            ReadOnlySequence<byte> buffer = result.Buffer;
            SequencePosition? newline = buffer.PositionOf((byte)'\n');

            if (newline is not null)
            {
                var line = buffer.Slice(0, newline.Value);
                byte[]? message = line.Length <= TransportMessages.MaxSubscriptionBytes
                    ? line.ToArray()
                    : null;
                reader.AdvanceTo(buffer.GetPosition(1, newline.Value));
                return message;
            }

            if (buffer.Length > TransportMessages.MaxSubscriptionBytes || result.IsCompleted || result.IsCanceled)
            {
                reader.AdvanceTo(buffer.End);
                return null;
            }

            reader.AdvanceTo(buffer.Start, buffer.End);
        }
    }
}
#pragma warning restore CA2252
