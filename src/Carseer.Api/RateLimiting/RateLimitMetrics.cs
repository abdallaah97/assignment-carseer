using System.Diagnostics.Metrics;

namespace Carseer.Api.RateLimiting;

public sealed class RateLimitMetrics : IDisposable
{
    public const string MeterName = "Carseer.RateLimiting";

    private readonly Meter _meter;
    private readonly Counter<long> _rejected;
    private readonly Counter<long> _attacksDetected;

    public RateLimitMetrics(IMeterFactory meterFactory)
    {
        _meter = meterFactory.Create(MeterName);

        _rejected = _meter.CreateCounter<long>(
            "carseer.ratelimit.rejected", "{request}", "Requests rejected with 429.");

        _attacksDetected = _meter.CreateCounter<long>(
            "carseer.ratelimit.attacks_detected", "{event}", "Clients that crossed the sustained-abuse threshold.");
    }

    // Tagged by policy, never by client: an IP tag makes cardinality unbounded.
    public void RecordRejection(string policy) =>
        _rejected.Add(1, new KeyValuePair<string, object?>("policy", policy));

    public void RecordAttackDetected() => _attacksDetected.Add(1);

    public void Dispose() => _meter.Dispose();
}
