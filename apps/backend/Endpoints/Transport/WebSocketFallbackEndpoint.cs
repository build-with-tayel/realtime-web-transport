using OrderTracker.Services.Transport;

namespace OrderTracker.Endpoints.Transport;

public static class WebSocketFallbackEndpoint
{
    public static IEndpointRouteBuilder MapWebSocketFallbackEndpoint(this IEndpointRouteBuilder endpoints)
    {
        endpoints.MapGet("/ws-fallback", HandleAsync)
            .WithName("WebSocketFallback")
            .WithSummary("Connect to the Expo WebSocket fallback")
            .WithDescription("""
                Upgrade to a WebSocket and send one UTF-8 JSON message:

                `{"type":"subscribe","orderId":"ORD-0001"}`

                The server sends the current status, then newer versions until Delivered, followed by a normal close.
                Invalid subscriptions and missing orders receive a JSON error message.
                Use ws://localhost:5069/ws-fallback with a WebSocket client.
                """)
            .WithTags("WebSocket fallback")
            .Produces(StatusCodes.Status101SwitchingProtocols)
            .ProducesProblem(StatusCodes.Status400BadRequest);

        return endpoints;
    }

    private static async Task<IResult> HandleAsync(HttpContext context, WebSocketFallbackHandler handler)
    {
        if (!context.WebSockets.IsWebSocketRequest)
        {
            return TypedResults.Problem(statusCode: StatusCodes.Status400BadRequest, title: "WebSocket upgrade required");
        }

        using var socket = await context.WebSockets.AcceptWebSocketAsync();
        await handler.RunAsync(socket, context.RequestAborted);
        return TypedResults.Empty;
    }
}
