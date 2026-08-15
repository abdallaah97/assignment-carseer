using Carseer.Infrastructure.Nhtsa;
using Carseer.Infrastructure.Tests.TestSupport;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using StackExchange.Redis;

namespace Carseer.Infrastructure.Tests;

public sealed class CachingNhtsaVehicleDataProviderTests(RedisFixture fixture)
    : IClassFixture<RedisFixture>, IAsyncLifetime
{
    public Task InitializeAsync() => fixture.FlushAsync();

    public Task DisposeAsync() => Task.CompletedTask;

    private CachingNhtsaVehicleDataProvider CreateSut(
        CountingNhtsaHttpMessageHandler handler, NhtsaCacheOptions? options = null)
    {
        var httpClient = new HttpClient(handler) { BaseAddress = new Uri("https://vpic.nhtsa.dot.gov/api/vehicles/") };
        var apiClient = new NhtsaApiClient(httpClient, NullLogger<NhtsaApiClient>.Instance);
        return new CachingNhtsaVehicleDataProvider(
            apiClient,
            fixture.Multiplexer,
            Options.Create(options ?? new NhtsaCacheOptions()),
            NullLogger<CachingNhtsaVehicleDataProvider>.Instance);
    }

    [Fact]
    public async Task GetMakesAsync_SecondCall_IsServedFromCache()
    {
        var handler = new CountingNhtsaHttpMessageHandler();
        var sut = CreateSut(handler);

        await sut.GetMakesAsync(CancellationToken.None);
        await sut.GetMakesAsync(CancellationToken.None);

        Assert.Equal(1, handler.CallCount);
    }

    [Fact]
    public async Task GetMakesAsync_SetsA24HourTtlInRedis()
    {
        var handler = new CountingNhtsaHttpMessageHandler();
        var sut = CreateSut(handler, new NhtsaCacheOptions { ReferenceDataTtl = TimeSpan.FromHours(24) });

        await sut.GetMakesAsync(CancellationToken.None);

        var ttl = await fixture.Multiplexer.GetDatabase().KeyTimeToLiveAsync("carseer:nhtsa:makes");
        Assert.NotNull(ttl);
        Assert.InRange(ttl.Value, TimeSpan.FromHours(23.9), TimeSpan.FromHours(24));
    }

    [Fact]
    public async Task GetModelsAsync_SetsA12HourTtl_ShorterThanTheReferenceDataTiers()
    {
        var handler = new CountingNhtsaHttpMessageHandler();
        var sut = CreateSut(handler, new NhtsaCacheOptions { ModelsTtl = TimeSpan.FromHours(12) });

        await sut.GetModelsAsync(1, 2020, "Sedan", CancellationToken.None);

        var ttl = await fixture.Multiplexer.GetDatabase()
            .KeyTimeToLiveAsync("carseer:nhtsa:models:1:2020:sedan");
        Assert.NotNull(ttl);
        Assert.InRange(ttl.Value, TimeSpan.FromHours(11.9), TimeSpan.FromHours(12));
    }

    [Fact]
    public async Task Cache_ActuallyExpires_UsingAShortTestTtl()
    {
        var handler = new CountingNhtsaHttpMessageHandler();
        var options = new NhtsaCacheOptions { ReferenceDataTtl = TimeSpan.FromMilliseconds(300) };
        var sut = CreateSut(handler, options);

        await sut.GetMakesAsync(CancellationToken.None);
        Assert.Equal(1, handler.CallCount);

        await Task.Delay(TimeSpan.FromMilliseconds(600));

        await sut.GetMakesAsync(CancellationToken.None);
        Assert.Equal(2, handler.CallCount);
    }

    [Fact]
    public async Task GetVehicleTypesForMakeAsync_DifferentMakeIds_AreCachedSeparately()
    {
        var handler = new CountingNhtsaHttpMessageHandler();
        var sut = CreateSut(handler);

        await sut.GetVehicleTypesForMakeAsync(1, CancellationToken.None);
        await sut.GetVehicleTypesForMakeAsync(2, CancellationToken.None);
        await sut.GetVehicleTypesForMakeAsync(1, CancellationToken.None);

        Assert.Equal(2, handler.CallCount);
    }

    [Fact]
    public async Task GetModelsAsync_DifferentParameterCombinations_AreCachedSeparately()
    {
        var handler = new CountingNhtsaHttpMessageHandler();
        var sut = CreateSut(handler);

        await sut.GetModelsAsync(1, 2020, "Sedan", CancellationToken.None);
        await sut.GetModelsAsync(1, 2021, "Sedan", CancellationToken.None);
        await sut.GetModelsAsync(1, 2020, "Truck", CancellationToken.None);
        await sut.GetModelsAsync(2, 2020, "Sedan", CancellationToken.None);
        await sut.GetModelsAsync(1, 2020, "Sedan", CancellationToken.None);
        await sut.GetModelsAsync(1, 2020, "SEDAN", CancellationToken.None);

        Assert.Equal(4, handler.CallCount);
    }

    [Fact]
    public async Task ConcurrentRequestsForSameMissingKey_OnOneInstance_TriggerOnlyOneNhtsaCall()
    {
        var handler = new CountingNhtsaHttpMessageHandler { Delay = TimeSpan.FromMilliseconds(300) };
        var sut = CreateSut(handler);

        var results = await Task.WhenAll(Enumerable.Range(0, 10).Select(_ => sut.GetMakesAsync(CancellationToken.None)));

        Assert.Equal(1, handler.CallCount);
        Assert.All(results, r => Assert.Equal("TEST MAKE", Assert.Single(r).Name));
    }

    [Fact]
    public async Task ConcurrentRequestsForSameMissingKey_AcrossTwoInstances_TriggerOnlyOneNhtsaCall()
    {
        var handler = new CountingNhtsaHttpMessageHandler { Delay = TimeSpan.FromMilliseconds(300) };
        var instanceA = CreateSut(handler);
        var instanceB = CreateSut(handler);

        var tasks = Enumerable.Range(0, 5).Select(_ => instanceA.GetMakesAsync(CancellationToken.None))
            .Concat(Enumerable.Range(0, 5).Select(_ => instanceB.GetMakesAsync(CancellationToken.None)));
        var results = await Task.WhenAll(tasks);

        Assert.Equal(1, handler.CallCount);
        Assert.All(results, r => Assert.Equal("TEST MAKE", Assert.Single(r).Name));
    }

    [Fact]
    public async Task GetMakesAsync_FallsBackToNhtsaDirectly_WhenRedisIsUnavailable()
    {
        var handler = new CountingNhtsaHttpMessageHandler();
        var httpClient = new HttpClient(handler) { BaseAddress = new Uri("https://vpic.nhtsa.dot.gov/api/vehicles/") };
        var apiClient = new NhtsaApiClient(httpClient, NullLogger<NhtsaApiClient>.Instance);

        var unreachable = ConfigurationOptions.Parse("localhost:1");
        unreachable.AbortOnConnectFail = false;
        unreachable.ConnectTimeout = 200;
        unreachable.ConnectRetry = 0;
        await using var brokenMultiplexer = await ConnectionMultiplexer.ConnectAsync(unreachable);

        var sut = new CachingNhtsaVehicleDataProvider(
            apiClient,
            brokenMultiplexer,
            Options.Create(new NhtsaCacheOptions()),
            NullLogger<CachingNhtsaVehicleDataProvider>.Instance);

        var result = await sut.GetMakesAsync(CancellationToken.None);

        Assert.Equal("TEST MAKE", Assert.Single(result).Name);
        Assert.Equal(1, handler.CallCount);
    }
}
