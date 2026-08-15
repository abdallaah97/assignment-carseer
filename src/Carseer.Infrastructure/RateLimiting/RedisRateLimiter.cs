using Carseer.Application.Interfaces;
using Microsoft.Extensions.Logging;
using StackExchange.Redis;

namespace Carseer.Infrastructure.RateLimiting;

public sealed class RedisRateLimiter(IConnectionMultiplexer redis, ILogger<RedisRateLimiter> logger) : IRateLimiter
{
    private const string KeyPrefix = "carseer:ratelimit:";

    // One script: an INCR without its PEXPIRE leaves a counter with no TTL, locking that client out.
    private const string IncrementScript = """
        local count = redis.call("incr", KEYS[1])
        if count == 1 then
            redis.call("pexpire", KEYS[1], ARGV[1])
        end
        return { count, redis.call("pttl", KEYS[1]) }
        """;

    private IDatabase Db => redis.GetDatabase();

    public async Task<RateLimitDecision> TryAcquireAsync(string key, int permitLimit, TimeSpan window)
    {
        try
        {
            var raw = await Db.ScriptEvaluateAsync(
                IncrementScript,
                [(RedisKey)(KeyPrefix + key)],
                [(RedisValue)(long)window.TotalMilliseconds]);

            var result = (RedisValue[]?)raw;
            if (result is not [var rawCount, var rawTtl])
            {
                logger.LogWarning("Unexpected rate-limit script result for {Key}; allowing the request", key);
                return RateLimitDecision.FailedOpen(permitLimit);
            }

            var count = (long)rawCount;
            var ttlMilliseconds = (long)rawTtl;

            var retryAfter = ttlMilliseconds > 0 ? TimeSpan.FromMilliseconds(ttlMilliseconds) : window;

            return new RateLimitDecision(count <= permitLimit, count, permitLimit, retryAfter);
        }
        catch (RedisException ex)
        {
            logger.LogWarning(ex, "Redis unavailable counting rate-limit key {Key}; allowing the request", key);
            return RateLimitDecision.FailedOpen(permitLimit);
        }
    }

    public async Task<bool> TryMarkOnceAsync(string key, TimeSpan window)
    {
        try
        {
            return await Db.StringSetAsync(KeyPrefix + key, "1", window, When.NotExists);
        }
        catch (RedisException ex)
        {
            logger.LogWarning(ex, "Redis unavailable claiming key {Key}; treating it as already claimed", key);
            return false;
        }
    }
}
