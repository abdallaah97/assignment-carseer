using System.Net;
using System.Net.Http.Json;
using Carseer.Api.Tests.TestSupport;
using Carseer.Application.Interfaces;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Moq;

namespace Carseer.Api.Tests;

public sealed class RateLimitingTests
{
    private sealed class RateLimitedApiFactory(IRateLimiter limiter) : CarseerApiFactory
    {
        protected override bool RateLimitingEnabled => true;

        protected override void ConfigureTestServices(IServiceCollection services)
        {
            services.RemoveAll<IRateLimiter>();
            services.AddSingleton(limiter);
        }
    }

    private static Mock<IRateLimiter> StubLimiter(params string[] rejectKeysContaining)
    {
        var limiter = new Mock<IRateLimiter>();

        limiter.Setup(l => l.TryAcquireAsync(It.IsAny<string>(), It.IsAny<int>(), It.IsAny<TimeSpan>()))
            .ReturnsAsync((string key, int permitLimit, TimeSpan _) =>
                rejectKeysContaining.Any(fragment => key.Contains(fragment, StringComparison.Ordinal))
                    ? new RateLimitDecision(false, permitLimit + 1, permitLimit, TimeSpan.FromSeconds(30))
                    : new RateLimitDecision(true, 1, permitLimit, TimeSpan.FromSeconds(30)));

        limiter.Setup(l => l.TryMarkOnceAsync(It.IsAny<string>(), It.IsAny<TimeSpan>()))
            .ReturnsAsync(true);

        return limiter;
    }

    [Fact]
    public async Task Serves_the_request_normally_when_inside_the_limit()
    {
        using var factory = new RateLimitedApiFactory(StubLimiter().Object);
        using var client = factory.CreateClient();

        var response = await client.GetAsync("/api/makes");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Fact]
    public async Task Returns_429_with_problem_details_and_retry_after_when_over_the_limit()
    {
        using var factory = new RateLimitedApiFactory(StubLimiter("general:").Object);
        using var client = factory.CreateClient();

        var response = await client.GetAsync("/api/makes");

        Assert.Equal(HttpStatusCode.TooManyRequests, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
        Assert.Equal(TimeSpan.FromSeconds(30), response.Headers.RetryAfter?.Delta);

        var problem = await response.Content.ReadFromJsonAsync<ProblemDetails>();
        Assert.Equal(429, problem?.Status);
        Assert.Equal("Too many requests", problem?.Title);
        Assert.Equal("/api/makes", problem?.Instance);
    }

    [Fact]
    public async Task Does_not_put_cache_control_on_a_rejection()
    {
        using var factory = new RateLimitedApiFactory(StubLimiter("general:").Object);
        using var client = factory.CreateClient();

        var response = await client.GetAsync("/api/makes");

        Assert.Null(response.Headers.CacheControl);
    }

    // Without a pinned proxy, a forged header must not buy the caller a fresh allowance.
    [Fact]
    public async Task Ignores_a_forged_x_forwarded_for_header()
    {
        var limiter = StubLimiter();
        using var factory = new RateLimitedApiFactory(limiter.Object);
        using var client = factory.CreateClient();

        client.DefaultRequestHeaders.Add("X-Forwarded-For", "203.0.113.77");
        await client.GetAsync("/api/makes");

        limiter.Verify(
            l => l.TryAcquireAsync(It.Is<string>(key => key.Contains("203.0.113.77", StringComparison.Ordinal)),
                                   It.IsAny<int>(), It.IsAny<TimeSpan>()),
            Times.Never);
    }

    [Fact]
    public async Task Applies_the_tighter_policy_to_the_models_endpoint()
    {
        var limiter = StubLimiter();
        using var factory = new RateLimitedApiFactory(limiter.Object);
        using var client = factory.CreateClient();

        await client.GetAsync("/api/models?makeId=440&year=2015&vehicleType=car");

        limiter.Verify(
            l => l.TryAcquireAsync(It.Is<string>(key => key.StartsWith("expensive:", StringComparison.Ordinal)),
                                   20, It.IsAny<TimeSpan>()),
            Times.Once);
    }

    [Fact]
    public async Task Applies_the_general_policy_to_the_cheap_endpoints()
    {
        var limiter = StubLimiter();
        using var factory = new RateLimitedApiFactory(limiter.Object);
        using var client = factory.CreateClient();

        await client.GetAsync("/api/makes");
        await client.GetAsync("/api/makes/440/vehicle-types");

        limiter.Verify(
            l => l.TryAcquireAsync(It.Is<string>(key => key.StartsWith("general:", StringComparison.Ordinal)),
                                   60, It.IsAny<TimeSpan>()),
            Times.Exactly(2));
    }

    [Fact]
    public async Task Never_limits_the_spa_shell_or_static_assets()
    {
        var limiter = StubLimiter();
        using var factory = new RateLimitedApiFactory(limiter.Object);
        using var client = factory.CreateClient();

        await client.GetAsync("/");
        await client.GetAsync("/favicon.ico");

        limiter.Verify(
            l => l.TryAcquireAsync(It.IsAny<string>(), It.IsAny<int>(), It.IsAny<TimeSpan>()),
            Times.Never);
    }

    [Fact]
    public async Task Skips_the_limiter_entirely_when_disabled()
    {
        var limiter = StubLimiter();
        using var factory = new CarseerApiFactoryWithLimiter(limiter.Object);
        using var client = factory.CreateClient();

        await client.GetAsync("/api/makes");

        limiter.Verify(
            l => l.TryAcquireAsync(It.IsAny<string>(), It.IsAny<int>(), It.IsAny<TimeSpan>()),
            Times.Never);
    }

    private sealed class CarseerApiFactoryWithLimiter(IRateLimiter limiter) : CarseerApiFactory
    {
        protected override void ConfigureTestServices(IServiceCollection services)
        {
            services.RemoveAll<IRateLimiter>();
            services.AddSingleton(limiter);
        }
    }

    [Fact]
    public async Task Raises_one_alert_when_a_client_keeps_hitting_the_limit()
    {
        var limiter = StubLimiter("general:", "rejections:");
        using var factory = new RateLimitedApiFactory(limiter.Object);
        using var client = factory.CreateClient();

        await client.GetAsync("/api/makes");

        limiter.Verify(
            l => l.TryMarkOnceAsync(It.Is<string>(key => key.StartsWith("alert:", StringComparison.Ordinal)),
                                    It.IsAny<TimeSpan>()),
            Times.Once);
    }

    [Fact]
    public async Task Does_not_alert_for_an_isolated_rejection()
    {
        var limiter = StubLimiter("general:");
        using var factory = new RateLimitedApiFactory(limiter.Object);
        using var client = factory.CreateClient();

        await client.GetAsync("/api/makes");

        limiter.Verify(
            l => l.TryMarkOnceAsync(It.IsAny<string>(), It.IsAny<TimeSpan>()),
            Times.Never);
    }
}
