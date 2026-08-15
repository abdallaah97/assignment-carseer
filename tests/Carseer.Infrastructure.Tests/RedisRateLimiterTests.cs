using Carseer.Infrastructure.RateLimiting;
using Carseer.Infrastructure.Tests.TestSupport;
using Microsoft.Extensions.Logging.Abstractions;
using StackExchange.Redis;

namespace Carseer.Infrastructure.Tests;

public sealed class RedisRateLimiterTests(RedisFixture redis) : IClassFixture<RedisFixture>, IAsyncLifetime
{
    private static readonly TimeSpan Window = TimeSpan.FromMinutes(1);

    public Task InitializeAsync() => redis.FlushAsync();

    public Task DisposeAsync() => Task.CompletedTask;

    private RedisRateLimiter CreateLimiter() =>
        new(redis.Multiplexer, NullLogger<RedisRateLimiter>.Instance);

    [Fact]
    public async Task Allows_requests_up_to_the_limit_then_rejects()
    {
        var limiter = CreateLimiter();

        for (var i = 1; i <= 3; i++)
        {
            var allowed = await limiter.TryAcquireAsync("general:198.51.100.7", permitLimit: 3, Window);
            Assert.True(allowed.IsAllowed, $"request {i} of 3 should be inside the limit");
            Assert.Equal(i, allowed.Count);
        }

        var rejected = await limiter.TryAcquireAsync("general:198.51.100.7", permitLimit: 3, Window);

        Assert.False(rejected.IsAllowed);
        Assert.Equal(4, rejected.Count);
    }

    [Fact]
    public async Task Counts_each_client_separately()
    {
        var limiter = CreateLimiter();

        await limiter.TryAcquireAsync("general:198.51.100.1", permitLimit: 1, Window);
        var exhausted = await limiter.TryAcquireAsync("general:198.51.100.1", permitLimit: 1, Window);
        var otherClient = await limiter.TryAcquireAsync("general:198.51.100.2", permitLimit: 1, Window);

        Assert.False(exhausted.IsAllowed);
        Assert.True(otherClient.IsAllowed, "one client exhausting its allowance must not throttle another");
    }

    [Fact]
    public async Task Counts_each_policy_separately()
    {
        var limiter = CreateLimiter();

        await limiter.TryAcquireAsync("expensive:198.51.100.3", permitLimit: 1, Window);
        var sameClientOtherPolicy = await limiter.TryAcquireAsync("general:198.51.100.3", permitLimit: 1, Window);

        Assert.True(sameClientOtherPolicy.IsAllowed,
            "the tight /api/models allowance must not consume the general one for the same client");
    }

    [Fact]
    public async Task Stamps_the_window_expiry_when_creating_the_counter()
    {
        var limiter = CreateLimiter();

        await limiter.TryAcquireAsync("general:198.51.100.4", permitLimit: 5, TimeSpan.FromMinutes(30));
        var ttl = await redis.Multiplexer.GetDatabase().KeyTimeToLiveAsync("carseer:ratelimit:general:198.51.100.4");

        Assert.NotNull(ttl);
        Assert.InRange(ttl!.Value, TimeSpan.FromMinutes(29), TimeSpan.FromMinutes(30));
    }

    [Fact]
    public async Task Reports_time_remaining_so_the_caller_can_set_retry_after()
    {
        var limiter = CreateLimiter();

        await limiter.TryAcquireAsync("general:198.51.100.5", permitLimit: 1, TimeSpan.FromMinutes(10));
        var rejected = await limiter.TryAcquireAsync("general:198.51.100.5", permitLimit: 1, TimeSpan.FromMinutes(10));

        Assert.False(rejected.IsAllowed);
        Assert.InRange(rejected.RetryAfter, TimeSpan.FromMinutes(9), TimeSpan.FromMinutes(10));
    }

    [Fact]
    public async Task Allowance_returns_once_the_window_expires()
    {
        var limiter = CreateLimiter();

        await limiter.TryAcquireAsync("general:198.51.100.6", permitLimit: 1, TimeSpan.FromMilliseconds(300));
        var duringWindow = await limiter.TryAcquireAsync("general:198.51.100.6", permitLimit: 1, TimeSpan.FromMilliseconds(300));

        await Task.Delay(TimeSpan.FromMilliseconds(500));
        var afterWindow = await limiter.TryAcquireAsync("general:198.51.100.6", permitLimit: 1, TimeSpan.FromMilliseconds(300));

        Assert.False(duringWindow.IsAllowed);
        Assert.True(afterWindow.IsAllowed, "the fixed window must release the client once it elapses");
        Assert.Equal(1, afterWindow.Count);
    }

    [Fact]
    public async Task Shares_one_allowance_across_independent_instances()
    {
        var instanceA = CreateLimiter();
        var instanceB = CreateLimiter();

        await instanceA.TryAcquireAsync("general:203.0.113.9", permitLimit: 2, Window);
        await instanceB.TryAcquireAsync("general:203.0.113.9", permitLimit: 2, Window);
        var thirdRequest = await instanceA.TryAcquireAsync("general:203.0.113.9", permitLimit: 2, Window);

        Assert.False(thirdRequest.IsAllowed);
        Assert.Equal(3, thirdRequest.Count);
    }

    [Fact]
    public async Task Concurrent_requests_are_all_counted()
    {
        var limiter = CreateLimiter();

        var results = await Task.WhenAll(Enumerable.Range(0, 20)
            .Select(_ => limiter.TryAcquireAsync("general:203.0.113.10", permitLimit: 5, Window)));

        Assert.Equal(5, results.Count(r => r.IsAllowed));
        Assert.Equal(15, results.Count(r => !r.IsAllowed));
    }

    [Fact]
    public async Task Marks_a_key_once_per_window()
    {
        var limiter = CreateLimiter();

        var first = await limiter.TryMarkOnceAsync("alert:203.0.113.11", Window);
        var second = await limiter.TryMarkOnceAsync("alert:203.0.113.11", Window);

        Assert.True(first, "the first caller raises the alert");
        Assert.False(second, "later callers stay silent so the attack cannot flood the logs");
    }

    [Fact]
    public async Task Allows_requests_when_redis_is_unreachable()
    {
        var unreachable = ConfigurationOptions.Parse("localhost:6399");
        unreachable.AbortOnConnectFail = false;
        unreachable.ConnectTimeout = 200;
        unreachable.ConnectRetry = 0;

        using var multiplexer = await ConnectionMultiplexer.ConnectAsync(unreachable);
        var limiter = new RedisRateLimiter(multiplexer, NullLogger<RedisRateLimiter>.Instance);

        var decision = await limiter.TryAcquireAsync("general:203.0.113.12", permitLimit: 1, Window);

        Assert.True(decision.IsAllowed);
    }
}
