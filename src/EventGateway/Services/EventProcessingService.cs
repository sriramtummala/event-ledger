using EventGateway.Clients;
using EventGateway.Contracts;
using EventGateway.Models;

namespace EventGateway.Services;

public class EventProcessingService(
    EventService events,
    AccountServiceClient accountClient,
    ILogger<EventProcessingService> logger)
{
    public async Task<(EventResponse Response, bool Created)> SubmitAsync(SubmitEventRequest request, CancellationToken ct)
    {
        var (response, record, created) = await events.SubmitEventAsync(request, ct);
        if (!created)
        {
            // Duplicate of an already-processed (or already-attempted) event — never re-apply.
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
            return (response with { Status = nameof(EventStatus.Applied) }, true);
        }
        catch (AccountServiceUnavailableException ex)
        {
            await events.UpdateStatusAsync(record.Id, EventStatus.Failed, ex.Message, ct);
            logger.LogWarning("Event {EventId} stored but not applied — Account Service unavailable: {Reason}",
                record.EventId, ex.Message);
            throw;
        }
    }
}
