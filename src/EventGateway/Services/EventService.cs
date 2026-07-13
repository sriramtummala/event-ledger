using System.Text.Json;
using EventGateway.Contracts;
using EventGateway.Data;
using EventGateway.Models;
using Microsoft.EntityFrameworkCore;

namespace EventGateway.Services;

public class InvalidEventException(string message) : Exception(message);

public class EventService(EventDbContext db, ILogger<EventService> logger)
{
    public async Task<(EventResponse Response, EventRecord Record, bool Created)> SubmitEventAsync(
        SubmitEventRequest request, CancellationToken ct)
    {
        Validate(request);

        var existing = await db.Events.AsNoTracking()
            .FirstOrDefaultAsync(e => e.EventId == request.EventId, ct);
        if (existing is not null)
        {
            logger.LogInformation("Duplicate event {EventId} for account {AccountId} received, returning original", request.EventId, request.AccountId);
            return (ToResponse(existing, isDuplicate: true), existing, false);
        }

        var record = new EventRecord
        {
            EventId = request.EventId,
            AccountId = request.AccountId,
            Type = Enum.Parse<EventType>(request.Type, ignoreCase: true),
            Amount = request.Amount,
            Currency = request.Currency,
            EventTimestamp = request.EventTimestamp,
            MetadataJson = request.Metadata is null ? null : JsonSerializer.Serialize(request.Metadata),
            Status = EventStatus.Pending,
            ReceivedAt = DateTimeOffset.UtcNow
        };
        db.Events.Add(record);

        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException)
        {
            db.Entry(record).State = EntityState.Detached;
            var raceWinner = await db.Events.AsNoTracking().FirstAsync(e => e.EventId == request.EventId, ct);
            return (ToResponse(raceWinner, isDuplicate: true), raceWinner, false);
        }

        return (ToResponse(record, isDuplicate: false), record, true);
    }

    public async Task UpdateStatusAsync(int recordId, EventStatus status, string? errorMessage, CancellationToken ct)
    {
        var record = await db.Events.FirstAsync(e => e.Id == recordId, ct);
        record.Status = status;
        record.ErrorMessage = errorMessage;
        await db.SaveChangesAsync(ct);
    }

    public async Task<EventResponse?> GetByIdAsync(string eventId, CancellationToken ct)
    {
        var record = await db.Events.AsNoTracking().FirstOrDefaultAsync(e => e.EventId == eventId, ct);
        return record is null ? null : ToResponse(record, isDuplicate: false);
    }

    public async Task<IReadOnlyList<EventResponse>> ListByAccountAsync(string accountId, CancellationToken ct)
    {
        var records = await db.Events.AsNoTracking()
            .Where(e => e.AccountId == accountId)
            .OrderBy(e => e.EventTimestamp)
            .ToListAsync(ct);

        return records.Select(r => ToResponse(r, isDuplicate: false)).ToList();
    }

    private static void Validate(SubmitEventRequest request)
    {
        if (string.IsNullOrWhiteSpace(request.EventId))
            throw new InvalidEventException("eventId is required.");
        if (string.IsNullOrWhiteSpace(request.AccountId))
            throw new InvalidEventException("accountId is required.");
        if (!Enum.TryParse<EventType>(request.Type, ignoreCase: true, out _))
            throw new InvalidEventException($"type must be CREDIT or DEBIT, got '{request.Type}'.");
        if (request.Amount <= 0)
            throw new InvalidEventException("amount must be greater than 0.");
        if (string.IsNullOrWhiteSpace(request.Currency))
            throw new InvalidEventException("currency is required.");
        if (request.EventTimestamp == default)
            throw new InvalidEventException("eventTimestamp is required.");
    }

    private static EventResponse ToResponse(EventRecord r, bool isDuplicate) => new(
        r.EventId,
        r.AccountId,
        r.Type.ToString(),
        r.Amount,
        r.Currency,
        r.EventTimestamp,
        r.MetadataJson is null ? null : JsonSerializer.Deserialize<Dictionary<string, object>>(r.MetadataJson),
        r.Status.ToString(),
        r.ReceivedAt,
        isDuplicate,
        r.ErrorMessage);
}
