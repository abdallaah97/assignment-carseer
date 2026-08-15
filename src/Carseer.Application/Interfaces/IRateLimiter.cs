namespace Carseer.Application.Interfaces;

public interface IRateLimiter
{
    Task<RateLimitDecision> TryAcquireAsync(string key, int permitLimit, TimeSpan window);

    Task<bool> TryMarkOnceAsync(string key, TimeSpan window);
}

public readonly record struct RateLimitDecision(bool IsAllowed, long Count, int PermitLimit, TimeSpan RetryAfter)
{
    public static RateLimitDecision FailedOpen(int permitLimit) => new(true, 0, permitLimit, TimeSpan.Zero);
}
