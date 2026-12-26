using Microsoft.AspNetCore.OpenApi;
using Microsoft.OpenApi;

namespace OrderTracker.OpenApi;

public sealed class TransportDocumentationTransformer : IOpenApiDocumentTransformer
{
    public Task TransformAsync(OpenApiDocument document, OpenApiDocumentTransformerContext context, CancellationToken cancellationToken)
    {
        document.Info.Title = "Order Tracker — WebTransport";
        document.Info.Description = """
            Create an order with POST /orders, connect using its ID, then execute POST /orders/{id}/advance three times.

            **WebTransport (local experimental HTTP/3)**: open [the browser demo](/webtransport-demo) when QUIC is enabled.
            It connects to https://localhost:7069/webtransport using the short-lived certificate hash,
            sends a newline-delimited subscribe message on a bidirectional stream, and receives status messages on a server-initiated unidirectional stream. Keep the subscribe stream open and send a ping every five seconds; the server releases idle subscriptions after 15 seconds.

            **WebSocket fallback (Expo)**: connect to ws://localhost:5069/ws-fallback using a WebSocket client.
            Each connection subscribes to one order with one JSON text message.

            Both transports use these messages:

            ```json
            {"type":"subscribe","orderId":"ORD-0001"}
            {"type":"status","orderId":"ORD-0001","status":"Preparing","updatedAt":"2026-12-26T12:00:00Z","version":1}
            {"type":"error","code":"order_not_found","message":"Order not found."}
            ```

            The server sends the current snapshot, followed by newer versions, and releases the subscription on completion, cancellation or disconnect.
            Use GET /transport to inspect the negotiated HTTP version. Swagger documents and executes the REST operations.
            """;
        return Task.CompletedTask;
    }
}
