namespace Carseer.Infrastructure.Nhtsa;

public sealed class NhtsaCacheOptions
{
    public const string SectionName = "NhtsaCache";

    public TimeSpan ReferenceDataTtl { get; init; } = TimeSpan.FromHours(24);

    public TimeSpan ModelsTtl { get; init; } = TimeSpan.FromHours(12);

    public TimeSpan LockTtl { get; init; } = TimeSpan.FromSeconds(10);

    public TimeSpan LockWaitTimeout { get; init; } = TimeSpan.FromSeconds(8);

    public TimeSpan LockPollInterval { get; init; } = TimeSpan.FromMilliseconds(50);
}
