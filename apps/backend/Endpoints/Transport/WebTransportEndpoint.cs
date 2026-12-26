using Microsoft.AspNetCore.Http.Features;
using OrderTracker.Services.Transport;

namespace OrderTracker.Endpoints.Transport;

public static class WebTransportEndpoint
{
    public static IEndpointRouteBuilder MapWebTransportEndpoint(this IEndpointRouteBuilder endpoints)
    {
        endpoints.MapMethods("/webtransport", ["CONNECT"], HandleAsync)
            .ExcludeFromDescription();

        return endpoints;
    }

#pragma warning disable CA2252 // Local experimental WebTransport endpoint.
    private static async Task<IResult> HandleAsync(HttpContext context, WebTransportConnectionHandler handler)
    {
        var feature = context.Features.Get<IHttpWebTransportFeature>();
        if (feature?.IsWebTransportRequest != true)
        {
            return TypedResults.Problem(statusCode: StatusCodes.Status400BadRequest, title: "WebTransport session required");
        }

        string origin = context.Request.Headers.Origin.ToString();
        if (!string.IsNullOrEmpty(origin) &&
            (!Uri.TryCreate(origin, UriKind.Absolute, out var uri) || !uri.IsLoopback))
        {
            return TypedResults.StatusCode(StatusCodes.Status403Forbidden);
        }

        await handler.RunAsync(feature, context.RequestAborted);
        return TypedResults.Empty;
    }
#pragma warning restore CA2252
}
