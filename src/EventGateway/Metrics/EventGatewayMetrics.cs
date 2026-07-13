using System.Diagnostics.Metrics;

namespace EventGateway.Metrics;

public class EventGatewayMetrics
{
    public const string MeterName = "EventGateway";

    private readonly Counter<long> _eventsTotal;
    private readonly Histogram<double> _processDurationMs;

    public EventGatewayMetrics(IMeterFactory meterFactory)
    {
        var meter = meterFactory.Create(MeterName);

        _eventsTotal = meter.CreateCounter<long>(
            "event_gateway.events.total",
            description: "Number of events submitted, tagged by outcome (applied, duplicate, failed, validation_error).");

        _processDurationMs = meter.CreateHistogram<double>(
            "event_gateway.event.process_duration",
            unit: "ms",
            description: "Time to validate, store, and apply a submitted event, tagged by outcome.");
    }

    public void RecordEvent(string outcome) =>
        _eventsTotal.Add(1, new KeyValuePair<string, object?>("outcome", outcome));

    public void RecordDuration(double elapsedMs, string outcome) =>
        _processDurationMs.Record(elapsedMs, new KeyValuePair<string, object?>("outcome", outcome));
}
