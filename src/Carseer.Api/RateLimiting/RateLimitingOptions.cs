namespace Carseer.Api.RateLimiting;

public sealed class RateLimitingOptions
{
    public const string SectionName = "RateLimiting";

    public bool Enabled { get; init; } = true;

    public RateLimitPolicyOptions General { get; init; } = new();

    // Tighter: /api/models keys come from caller input, so new combinations always miss the cache.
    public RateLimitPolicyOptions Expensive { get; init; } = new() { PermitLimit = 20 };

    public AttackDetectionOptions Detection { get; init; } = new();
}

public sealed class RateLimitPolicyOptions
{
    public int PermitLimit { get; init; } = 60;

    public TimeSpan Window { get; init; } = TimeSpan.FromMinutes(1);
}

public sealed class AttackDetectionOptions
{
    public int RejectionThreshold { get; init; } = 20;

    public TimeSpan Window { get; init; } = TimeSpan.FromMinutes(5);

    public TimeSpan AlertCooldown { get; init; } = TimeSpan.FromMinutes(5);
}
