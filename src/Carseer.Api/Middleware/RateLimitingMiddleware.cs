using System.Globalization;
using System.Net;
using System.Net.Sockets;
using Carseer.Api.RateLimiting;
using Carseer.Application.Interfaces;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Options;

namespace Carseer.Api.Middleware;

public sealed class RateLimitingMiddleware(
    RequestDelegate next,
    IOptions<RateLimitingOptions> options,
    RateLimitMetrics metrics,
    ILogger<RateLimitingMiddleware> logger)
{
    private const string UnknownClient = "unknown";
    private const string GeneralPolicy = "general";
    private const string ExpensivePolicy = "expensive";

    public async Task InvokeAsync(HttpContext context, IRateLimiter limiter)
    {
        var settings = options.Value;

        if (!settings.Enabled || !context.Request.Path.StartsWithSegments("/api"))
        {
            await next(context);
            return;
        }

        var client = ResolveClientKey(context);
        var (policyName, policy) = ResolvePolicy(context.Request.Path, settings);

        var decision = await limiter.TryAcquireAsync($"{policyName}:{client}", policy.PermitLimit, policy.Window);

        if (decision.IsAllowed)
        {
            await next(context);
            return;
        }

        await RejectAsync(context, client, policyName, decision, settings.Detection, limiter);
    }

    private static (string Name, RateLimitPolicyOptions Policy) ResolvePolicy(
        PathString path, RateLimitingOptions settings) =>
        path.StartsWithSegments("/api/models")
            ? (ExpensivePolicy, settings.Expensive)
            : (GeneralPolicy, settings.General);

    private async Task RejectAsync(
        HttpContext context,
        string client,
        string policyName,
        RateLimitDecision decision,
        AttackDetectionOptions detection,
        IRateLimiter limiter)
    {
        metrics.RecordRejection(policyName);

        logger.LogWarning(
            "Rate limit exceeded: {Client} made {Count} requests against the {Policy} policy (limit {Limit}) on {Path}",
            client, decision.Count, policyName, decision.PermitLimit, context.Request.Path);

        await DetectSustainedAbuseAsync(context, client, detection, limiter);

        var retryAfterSeconds = (int)Math.Ceiling(decision.RetryAfter.TotalSeconds);

        context.Response.StatusCode = StatusCodes.Status429TooManyRequests;
        context.Response.Headers.RetryAfter = retryAfterSeconds.ToString(CultureInfo.InvariantCulture);

        await context.Response.WriteAsJsonAsync(
            new ProblemDetails
            {
                Status = StatusCodes.Status429TooManyRequests,
                Title = "Too many requests",
                Detail = $"Rate limit exceeded. Retry after {retryAfterSeconds} seconds.",
                Instance = context.Request.Path,
            },
            options: null,
            contentType: "application/problem+json",
            cancellationToken: context.RequestAborted);
    }

    private async Task DetectSustainedAbuseAsync(
        HttpContext context, string client, AttackDetectionOptions detection, IRateLimiter limiter)
    {
        var rejections = await limiter.TryAcquireAsync(
            $"rejections:{client}", detection.RejectionThreshold, detection.Window);

        if (rejections.IsAllowed)
        {
            return;
        }

        // Alert once per incident, or the attack buries its own evidence.
        if (!await limiter.TryMarkOnceAsync($"alert:{client}", detection.AlertCooldown))
        {
            return;
        }

        metrics.RecordAttackDetected();

        logger.LogCritical(
            "Probable attack: {Client} exceeded the rate limit {Count} times within {Window}; most recent request {Method} {Path}",
            client, rejections.Count, detection.Window, context.Request.Method, context.Request.Path);
    }

    // Connection address only. X-Forwarded-For reaches this solely via UseForwardedHeaders, which
    // Program.cs enables only for explicitly pinned proxies - otherwise it is forgeable.
    private static string ResolveClientKey(HttpContext context)
    {
        var address = context.Connection.RemoteIpAddress;
        if (address is null)
        {
            return UnknownClient;
        }

        if (address.IsIPv4MappedToIPv6)
        {
            address = address.MapToIPv4();
        }

        if (address.AddressFamily != AddressFamily.InterNetworkV6)
        {
            return address.ToString();
        }

        // /64, not the full address: one subscriber gets a whole prefix to rotate through.
        var prefix = address.GetAddressBytes();
        Array.Clear(prefix, 8, 8);
        return $"{new IPAddress(prefix)}/64";
    }
}
