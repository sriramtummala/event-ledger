using System.Diagnostics.Metrics;

namespace AccountService.Metrics;

public class AccountServiceMetrics
{
    public const string MeterName = "AccountService";

    private readonly Counter<long> _transactionsTotal;
    private readonly Histogram<double> _applyDurationMs;

    public AccountServiceMetrics(IMeterFactory meterFactory)
    {
        var meter = meterFactory.Create(MeterName);

        _transactionsTotal = meter.CreateCounter<long>(
            "account_service.transactions.total",
            description: "Number of transaction requests processed, tagged by type and outcome.");

        _applyDurationMs = meter.CreateHistogram<double>(
            "account_service.transaction.apply_duration",
            unit: "ms",
            description: "Time to validate and persist a transaction request.");
    }

    public void RecordTransaction(string type, string outcome) =>
        _transactionsTotal.Add(1,
            new KeyValuePair<string, object?>("type", type),
            new KeyValuePair<string, object?>("outcome", outcome));

    public void RecordApplyDuration(double elapsedMs, string outcome) =>
        _applyDurationMs.Record(elapsedMs, new KeyValuePair<string, object?>("outcome", outcome));
}
