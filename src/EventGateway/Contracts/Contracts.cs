namespace EventGateway.Contracts;

public record SubmitEventRequest(
    string EventId,
    string AccountId,
    string Type,
    decimal Amount,
    string Currency,
    DateTimeOffset EventTimestamp,
    Dictionary<string, object>? Metadata);

public record EventResponse(
    string EventId,
    string AccountId,
    string Type,
    decimal Amount,
    string Currency,
    DateTimeOffset EventTimestamp,
    Dictionary<string, object>? Metadata,
    string Status,
    DateTimeOffset ReceivedAt,
    bool IsDuplicate,
    string? ErrorMessage);

public record ErrorResponse(string Error, string Message, string? TraceId);
