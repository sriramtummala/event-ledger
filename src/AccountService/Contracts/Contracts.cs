namespace AccountService.Contracts;

public record ApplyTransactionRequest(
    string EventId,
    string Type,
    decimal Amount,
    string Currency,
    DateTimeOffset EventTimestamp);

public record TransactionResponse(
    string EventId,
    string AccountId,
    string Type,
    decimal Amount,
    string Currency,
    DateTimeOffset EventTimestamp,
    DateTimeOffset AppliedAt,
    decimal Balance,
    bool IsDuplicate);

public record BalanceResponse(
    string AccountId,
    decimal Balance,
    string Currency,
    DateTimeOffset AsOf);

public record TransactionSummary(
    string EventId,
    string Type,
    decimal Amount,
    string Currency,
    DateTimeOffset EventTimestamp);

public record AccountDetailsResponse(
    string AccountId,
    decimal Balance,
    string Currency,
    int TransactionCount,
    IReadOnlyList<TransactionSummary> RecentTransactions);

public record ErrorResponse(string Error, string Message, string? TraceId);
