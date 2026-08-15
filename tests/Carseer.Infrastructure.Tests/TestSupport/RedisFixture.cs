using StackExchange.Redis;
using Testcontainers.Redis;

namespace Carseer.Infrastructure.Tests.TestSupport;

public sealed class RedisFixture : IAsyncLifetime
{
    private readonly RedisContainer _container = new RedisBuilder("redis:7-alpine").Build();

    public IConnectionMultiplexer Multiplexer { get; private set; } = null!;

    public async Task InitializeAsync()
    {
        await _container.StartAsync();
        var options = ConfigurationOptions.Parse(_container.GetConnectionString());
        options.AllowAdmin = true;
        Multiplexer = await ConnectionMultiplexer.ConnectAsync(options);
    }

    public async Task DisposeAsync()
    {
        await Multiplexer.CloseAsync();
        await _container.DisposeAsync();
    }

    public Task FlushAsync() =>
        Multiplexer.GetServer(Multiplexer.GetEndPoints()[0]).FlushDatabaseAsync();
}
