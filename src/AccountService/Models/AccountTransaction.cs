namespace AccountService.Models;

public enum TransactionType
{
    CREDIT,
    DEBIT
}

public class AccountTransaction
{
    public int Id { get; set; }
    public required string EventId { get; set; }
    public required string AccountId { get; set; }
    public required TransactionType Type { get; set; }
    public required decimal Amount { get; set; }
    public required string Currency { get; set; }
    public required DateTimeOffset EventTimestamp { get; set; }
    public DateTimeOffset AppliedAt { get; set; }
}
