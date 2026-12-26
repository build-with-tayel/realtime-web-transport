using Microsoft.AspNetCore.Http.HttpResults;
using OrderTracker.Interfaces.Orders;
using OrderTracker.Models.Orders;

namespace OrderTracker.Endpoints.Orders;

public static class AdvanceOrderEndpoint
{
    public static IEndpointRouteBuilder MapAdvanceOrderEndpoint(this IEndpointRouteBuilder endpoints)
    {
        endpoints.MapPost("/orders/{id}/advance", AdvanceOrder)
            .WithName("AdvanceOrder")
            .WithSummary("Advance an order")
            .WithDescription("Advances the order one step, increments its version and publishes the snapshot to active subscribers. Delivered orders retain their final version.")
            .WithTags("Orders")
            .Produces<Order>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status404NotFound);

        return endpoints;
    }

    private static Results<Ok<Order>, ProblemHttpResult> AdvanceOrder(string id, IOrderStore store)
    {
        return store.TryAdvance(id, out Order? order, out _) && order is not null
            ? TypedResults.Ok(order)
            : TypedResults.Problem(statusCode: StatusCodes.Status404NotFound, title: "Order not found", detail: $"No order with ID '{id}' exists.");
    }
}
