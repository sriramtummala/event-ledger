namespace EventGateway.Clients;

public record ApplyAccountTransactionRequest(
    string EventId,
    string Type,
    decimal Amount,
    string Currency,
    DateTimeOffset EventTimestamp);

public record AccountTransactionResult(
    string EventId,
    string AccountId,
    string Type,
    decimal Amount,
    string Currency,
    DateTimeOffset EventTimestamp,
    DateTimeOffset AppliedAt,
    decimal Balance,
    bool IsDuplicate);

public record AccountBalanceResult(
    string AccountId,
    decimal Balance,
    string Currency,
    DateTimeOffset AsOf);

public class AccountServiceUnavailableException(string message, Exception? inner = null) : Exception(message, inner);
