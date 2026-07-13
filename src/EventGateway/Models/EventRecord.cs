namespace EventGateway.Models;

public enum EventType
{
    CREDIT,
    DEBIT
}

public enum EventStatus
{
    Pending,
    Applied,
    Failed
}

public class EventRecord
{
    public int Id { get; set; }
    public required string EventId { get; set; }
    public required string AccountId { get; set; }
    public required EventType Type { get; set; }
    public required decimal Amount { get; set; }
    public required string Currency { get; set; }
    public required DateTimeOffset EventTimestamp { get; set; }
    public string? MetadataJson { get; set; }
    public EventStatus Status { get; set; } = EventStatus.Pending;
    public string? ErrorMessage { get; set; }
    public DateTimeOffset ReceivedAt { get; set; }
}
