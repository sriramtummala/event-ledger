using System.Diagnostics;
using AccountService.Contracts;
using AccountService.Data;
using AccountService.Services;
using Microsoft.EntityFrameworkCore;

namespace AccountService.Endpoints;

public static class AccountEndpoints
{
    public static void MapAccountEndpoints(this WebApplication app)
    {
        app.MapPost("/accounts/{accountId}/transactions", async (
            string accountId, ApplyTransactionRequest request, AccountLedgerService ledger, CancellationToken ct) =>
        {
            try
            {
                var (response, created) = await ledger.ApplyTransactionAsync(accountId, request, ct);
                return created
                    ? Results.Created($"/accounts/{accountId}/transactions/{response.EventId}", response)
                    : Results.Ok(response);
            }
            catch (InvalidTransactionException ex)
            {
                return Results.BadRequest(new ErrorResponse("ValidationError", ex.Message, Activity.Current?.TraceId.ToString()));
            }
        });

        app.MapGet("/accounts/{accountId}/balance", async (
            string accountId, AccountLedgerService ledger, CancellationToken ct) =>
        {
            if (!await ledger.AccountExistsAsync(accountId, ct))
                return Results.NotFound(new ErrorResponse("NotFound", $"Account '{accountId}' not found.", Activity.Current?.TraceId.ToString()));

            var balance = await ledger.ComputeBalanceAsync(accountId, ct);
            return Results.Ok(new BalanceResponse(accountId, balance, "USD", DateTimeOffset.UtcNow));
        });

        app.MapGet("/accounts/{accountId}", async (
            string accountId, AccountLedgerService ledger, CancellationToken ct) =>
        {
            var details = await ledger.GetAccountDetailsAsync(accountId, recentLimit: 20, ct);
            return details is null
                ? Results.NotFound(new ErrorResponse("NotFound", $"Account '{accountId}' not found.", Activity.Current?.TraceId.ToString()))
                : Results.Ok(details);
        });

        app.MapGet("/health", async (AccountDbContext db, CancellationToken ct) =>
        {
            var dbHealthy = await db.Database.CanConnectAsync(ct);
            return Results.Ok(new
            {
                status = dbHealthy ? "healthy" : "degraded",
                service = "account-service",
                timestamp = DateTimeOffset.UtcNow,
                dependencies = new { database = dbHealthy ? "connected" : "unreachable" }
            });
        });
    }
}
