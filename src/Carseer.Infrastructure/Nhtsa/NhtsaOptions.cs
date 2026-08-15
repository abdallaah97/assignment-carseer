namespace Carseer.Infrastructure.Nhtsa;

public sealed class NhtsaOptions
{
    public const string SectionName = "NhtsaApi";

    public required string BaseUrl { get; init; }

    public int TimeoutSeconds { get; init; } = 5;
}
