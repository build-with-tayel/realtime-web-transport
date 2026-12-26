using System.Net.Quic;
using OrderTracker.Contracts.Transport;

namespace OrderTracker.Endpoints.Diagnostics;

public static class TransportEndpoint
{
    public static IEndpointRouteBuilder MapTransportEndpoint(this IEndpointRouteBuilder endpoints)
    {
        endpoints.MapGet("/transport", (HttpContext context) => TypedResults.Ok(
                new TransportInfoResponse(context.Request.Protocol, context.Request.IsHttps, QuicListener.IsSupported)))
            .WithName("GetTransport")
            .WithSummary("Inspect the negotiated HTTP protocol")
            .WithTags("Diagnostics")
            .Produces<TransportInfoResponse>(StatusCodes.Status200OK);

        return endpoints;
    }
}
