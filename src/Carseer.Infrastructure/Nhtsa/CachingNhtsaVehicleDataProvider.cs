using System.Text.Json;
using Carseer.Application.Interfaces;
using Carseer.Domain.Entities;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using StackExchange.Redis;

namespace Carseer.Infrastructure.Nhtsa;

public sealed class CachingNhtsaVehicleDataProvider(
    NhtsaApiClient inner,
    IConnectionMultiplexer redis,
    IOptions<NhtsaCacheOptions> cacheOptions,
    ILogger<CachingNhtsaVehicleDataProvider> logger) : INhtsaVehicleDataProvider
{
    private const string KeyPrefix = "carseer:nhtsa:";
    private const string ReleaseLockScript = """
        if redis.call("get", KEYS[1]) == ARGV[1] then
            return redis.call("del", KEYS[1])
        else
            return 0
        end
        """;

    private enum LockResult { Acquired, HeldByPeer, Unavailable }

    private NhtsaCacheOptions Options => cacheOptions.Value;
    private IDatabase Db => redis.GetDatabase();

    public Task<IReadOnlyList<Make>> GetMakesAsync(CancellationToken cancellationToken) =>
        GetOrAddAsync($"{KeyPrefix}makes", Options.ReferenceDataTtl,
            () => inner.GetMakesAsync(cancellationToken));

    public Task<IReadOnlyList<VehicleType>> GetVehicleTypesForMakeAsync(int makeId, CancellationToken cancellationToken) =>
        GetOrAddAsync($"{KeyPrefix}types:{makeId}", Options.ReferenceDataTtl,
            () => inner.GetVehicleTypesForMakeAsync(makeId, cancellationToken));

    public Task<IReadOnlyList<Model>> GetModelsAsync(
        int makeId, int year, string vehicleType, CancellationToken cancellationToken) =>
        GetOrAddAsync($"{KeyPrefix}models:{makeId}:{year}:{vehicleType.ToLowerInvariant()}", Options.ModelsTtl,
            () => inner.GetModelsAsync(makeId, year, vehicleType, cancellationToken));

    private async Task<IReadOnlyList<T>> GetOrAddAsync<T>(
        string key, TimeSpan ttl, Func<Task<IReadOnlyList<T>>> factory)
    {
        var cached = await TryReadAsync<T>(key);
        if (cached is not null)
        {
            return cached;
        }

        var lockKey = $"{KeyPrefix}lock:{key}";
        var lockToken = Guid.NewGuid().ToString("N");
        var lockResult = await TryAcquireLockAsync(lockKey, lockToken);

        if (lockResult == LockResult.Unavailable)
        {
            return await factory();
        }

        if (lockResult == LockResult.HeldByPeer)
        {
            var awaited = await WaitForPeerToPopulateAsync<T>(key);
            return awaited ?? await factory();
        }

        try
        {
            var result = await factory();
            await TryWriteAsync(key, result, ttl);
            return result;
        }
        finally
        {
            await TryReleaseLockAsync(lockKey, lockToken);
        }
    }

    private async Task<IReadOnlyList<T>?> WaitForPeerToPopulateAsync<T>(string key)
    {
        var deadline = DateTime.UtcNow + Options.LockWaitTimeout;
        while (DateTime.UtcNow < deadline)
        {
            await Task.Delay(Options.LockPollInterval);
            var cached = await TryReadAsync<T>(key);
            if (cached is not null)
            {
                return cached;
            }
        }

        return null;
    }

    private async Task<IReadOnlyList<T>?> TryReadAsync<T>(string key)
    {
        try
        {
            RedisValue value = await Db.StringGetAsync(key);
            return value.IsNullOrEmpty ? null : JsonSerializer.Deserialize<List<T>>((string)value!);
        }
        catch (RedisException ex)
        {
            logger.LogWarning(ex, "Redis unavailable reading cache key {Key}; falling back to NHTSA directly", key);
            return null;
        }
    }

    private async Task TryWriteAsync<T>(string key, IReadOnlyList<T> value, TimeSpan ttl)
    {
        try
        {
            await Db.StringSetAsync(key, JsonSerializer.Serialize(value), ttl);
        }
        catch (RedisException ex)
        {
            logger.LogWarning(ex, "Redis unavailable writing cache key {Key}; result was not cached", key);
        }
    }

    private async Task<LockResult> TryAcquireLockAsync(string lockKey, string lockToken)
    {
        try
        {
            var acquired = await Db.StringSetAsync(lockKey, lockToken, Options.LockTtl, When.NotExists);
            return acquired ? LockResult.Acquired : LockResult.HeldByPeer;
        }
        catch (RedisException ex)
        {
            logger.LogWarning(ex, "Redis unavailable acquiring lock {LockKey}; proceeding without stampede protection", lockKey);
            return LockResult.Unavailable;
        }
    }

    private async Task TryReleaseLockAsync(string lockKey, string lockToken)
    {
        try
        {
            await Db.ScriptEvaluateAsync(ReleaseLockScript, [(RedisKey)lockKey], [(RedisValue)lockToken]);
        }
        catch (RedisException ex)
        {
            logger.LogWarning(ex, "Redis unavailable releasing lock {LockKey}; it will expire via TTL", lockKey);
        }
    }
}
