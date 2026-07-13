using System.Diagnostics;
using EventGateway.Contracts;
using EventGateway.Data;
using EventGateway.Services;

namespace EventGateway.Endpoints;

public static class EventEndpoints
{
    public static void MapEventEndpoints(this WebApplication app)
    {
        app.MapPost("/events", async (SubmitEventRequest request, EventService events, CancellationToken ct) =>
        {
            try
            {
                var (response, _, created) = await events.SubmitEventAsync(request, ct);
                return created
                    ? Results.Created($"/events/{response.EventId}", response)
                    : Results.Ok(response);
            }
            catch (InvalidEventException ex)
            {
                return Results.BadRequest(new ErrorResponse("ValidationError", ex.Message, Activity.Current?.TraceId.ToString()));
            }
        });

        app.MapGet("/events/{id}", async (string id, EventService events, CancellationToken ct) =>
        {
            var response = await events.GetByIdAsync(id, ct);
            return response is null
                ? Results.NotFound(new ErrorResponse("NotFound", $"Event '{id}' not found.", Activity.Current?.TraceId.ToString()))
                : Results.Ok(response);
        });

        app.MapGet("/events", async (string? account, EventService events, CancellationToken ct) =>
        {
            if (string.IsNullOrWhiteSpace(account))
                return Results.BadRequest(new ErrorResponse("ValidationError", "Query parameter 'account' is required.", Activity.Current?.TraceId.ToString()));

            var results = await events.ListByAccountAsync(account, ct);
            return Results.Ok(results);
        });

        app.MapGet("/health", async (EventDbContext db, CancellationToken ct) =>
        {
            var dbHealthy = await db.Database.CanConnectAsync(ct);
            return Results.Ok(new
            {
                status = dbHealthy ? "healthy" : "degraded",
                service = "event-gateway",
                timestamp = DateTimeOffset.UtcNow,
                dependencies = new { database = dbHealthy ? "connected" : "unreachable" }
            });
        });
    }
}
