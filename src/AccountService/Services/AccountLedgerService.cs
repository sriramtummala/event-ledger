using System.Diagnostics;
using AccountService.Contracts;
using AccountService.Data;
using AccountService.Metrics;
using AccountService.Models;
using Microsoft.EntityFrameworkCore;

namespace AccountService.Services;

public class InvalidTransactionException(string message) : Exception(message);

public class AccountLedgerService(AccountDbContext db, AccountServiceMetrics metrics, ILogger<AccountLedgerService> logger)
{
    public async Task<(TransactionResponse Response, bool Created)> ApplyTransactionAsync(
        string accountId, ApplyTransactionRequest request, CancellationToken ct)
    {
        var stopwatch = Stopwatch.StartNew();

        if (string.IsNullOrWhiteSpace(request.EventId))
            throw new InvalidTransactionException("eventId is required.");
        if (!Enum.TryParse<TransactionType>(request.Type, ignoreCase: true, out var type))
            throw new InvalidTransactionException($"type must be CREDIT or DEBIT, got '{request.Type}'.");
        if (request.Amount <= 0)
            throw new InvalidTransactionException("amount must be greater than 0.");
        if (string.IsNullOrWhiteSpace(request.Currency))
            throw new InvalidTransactionException("currency is required.");

        var existing = await db.Transactions.AsNoTracking()
            .FirstOrDefaultAsync(t => t.EventId == request.EventId, ct);
        if (existing is not null)
        {
            logger.LogInformation("Duplicate transaction event {EventId} for account {AccountId} ignored", request.EventId, accountId);
            var balance = await ComputeBalanceAsync(existing.AccountId, ct);
            metrics.RecordTransaction(existing.Type.ToString(), "duplicate");
            metrics.RecordApplyDuration(stopwatch.Elapsed.TotalMilliseconds, "duplicate");
            return (ToResponse(existing, balance, isDuplicate: true), false);
        }

        if (!await db.Accounts.AnyAsync(a => a.AccountId == accountId, ct))
        {
            db.Accounts.Add(new Account { AccountId = accountId, Currency = request.Currency, CreatedAt = DateTimeOffset.UtcNow });
        }

        var transaction = new AccountTransaction
        {
            EventId = request.EventId,
            AccountId = accountId,
            Type = type,
            Amount = request.Amount,
            Currency = request.Currency,
            EventTimestamp = request.EventTimestamp,
            AppliedAt = DateTimeOffset.UtcNow
        };
        db.Transactions.Add(transaction);

        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException)
        {
            // Lost a race against a concurrent submission of the same eventId.
            db.Entry(transaction).State = EntityState.Detached;
            var raceWinner = await db.Transactions.AsNoTracking()
                .FirstAsync(t => t.EventId == request.EventId, ct);
            var balance = await ComputeBalanceAsync(raceWinner.AccountId, ct);
            metrics.RecordTransaction(raceWinner.Type.ToString(), "duplicate");
            metrics.RecordApplyDuration(stopwatch.Elapsed.TotalMilliseconds, "duplicate");
            return (ToResponse(raceWinner, balance, isDuplicate: true), false);
        }

        var newBalance = await ComputeBalanceAsync(accountId, ct);
        metrics.RecordTransaction(type.ToString(), "applied");
        metrics.RecordApplyDuration(stopwatch.Elapsed.TotalMilliseconds, "applied");
        return (ToResponse(transaction, newBalance, isDuplicate: false), true);
    }

    public async Task<decimal> ComputeBalanceAsync(string accountId, CancellationToken ct)
    {
        var transactions = await db.Transactions.AsNoTracking()
            .Where(t => t.AccountId == accountId)
            .ToListAsync(ct);

        return transactions.Sum(t => t.Type == TransactionType.CREDIT ? t.Amount : -t.Amount);
    }

    public async Task<bool> AccountExistsAsync(string accountId, CancellationToken ct) =>
        await db.Accounts.AsNoTracking().AnyAsync(a => a.AccountId == accountId, ct);

    public async Task<AccountDetailsResponse?> GetAccountDetailsAsync(string accountId, int recentLimit, CancellationToken ct)
    {
        var account = await db.Accounts.AsNoTracking().FirstOrDefaultAsync(a => a.AccountId == accountId, ct);
        if (account is null) return null;

        var transactions = await db.Transactions.AsNoTracking()
            .Where(t => t.AccountId == accountId)
            .ToListAsync(ct);

        var balance = transactions.Sum(t => t.Type == TransactionType.CREDIT ? t.Amount : -t.Amount);
        var recent = transactions
            .OrderByDescending(t => t.EventTimestamp)
            .Take(recentLimit)
            .Select(t => new TransactionSummary(t.EventId, t.Type.ToString(), t.Amount, t.Currency, t.EventTimestamp))
            .ToList();

        return new AccountDetailsResponse(accountId, balance, account.Currency, transactions.Count, recent);
    }

    private static TransactionResponse ToResponse(AccountTransaction t, decimal balance, bool isDuplicate) =>
        new(t.EventId, t.AccountId, t.Type.ToString(), t.Amount, t.Currency, t.EventTimestamp, t.AppliedAt, balance, isDuplicate);
}
