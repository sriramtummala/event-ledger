using System.Diagnostics;
using EventGateway.Clients;
using EventGateway.Contracts;
using EventGateway.Metrics;
using EventGateway.Models;

namespace EventGateway.Services;

public class EventProcessingService(
    EventService events,
    AccountServiceClient accountClient,
    EventGatewayMetrics metrics,
    ILogger<EventProcessingService> logger)
{
    public async Task<(EventResponse Response, bool Created)> SubmitAsync(SubmitEventRequest request, CancellationToken ct)
    {
        var stopwatch = Stopwatch.StartNew();

        try
        {
            var (response, record, created) = await events.SubmitEventAsync(request, ct);
            if (!created)
            {
                // Duplicate of an already-processed (or already-attempted) event — never re-apply.
                metrics.RecordEvent("duplicate");
                metrics.RecordDuration(stopwatch.Elapsed.TotalMilliseconds, "duplicate");
                return (response, false);
            }

            var txnRequest = new ApplyAccountTransactionRequest(
                record.EventId, record.Type.ToString(), record.Amount, record.Currency, record.EventTimestamp);

            try
            {
                var result = await accountClient.ApplyTransactionAsync(record.AccountId, txnRequest, ct);
                await events.UpdateStatusAsync(record.Id, EventStatus.Applied, null, ct);
                logger.LogInformation("Event {EventId} applied to account {AccountId}, new balance {Balance}",
                    record.EventId, record.AccountId, result.Balance);
                metrics.RecordEvent("applied");
                metrics.RecordDuration(stopwatch.Elapsed.TotalMilliseconds, "applied");
                return (response with { Status = nameof(EventStatus.Applied) }, true);
            }
            catch (AccountServiceUnavailableException ex)
            {
                await events.UpdateStatusAsync(record.Id, EventStatus.Failed, ex.Message, ct);
                logger.LogWarning("Event {EventId} stored but not applied — Account Service unavailable: {Reason}",
                    record.EventId, ex.Message);
                metrics.RecordEvent("failed");
                metrics.RecordDuration(stopwatch.Elapsed.TotalMilliseconds, "failed");
                throw;
            }
        }
        catch (InvalidEventException)
        {
            metrics.RecordEvent("validation_error");
            metrics.RecordDuration(stopwatch.Elapsed.TotalMilliseconds, "validation_error");
            throw;
        }
    }
}
