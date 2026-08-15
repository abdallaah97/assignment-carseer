using System.Net.Http.Json;
using System.Text.Json;
using Carseer.Application.Interfaces;
using Carseer.Domain.Entities;
using Carseer.Domain.Exceptions;
using Microsoft.Extensions.Logging;

namespace Carseer.Infrastructure.Nhtsa;

public sealed class NhtsaApiClient(HttpClient httpClient, ILogger<NhtsaApiClient> logger) : INhtsaVehicleDataProvider
{
    public async Task<IReadOnlyList<Make>> GetMakesAsync(CancellationToken cancellationToken)
    {
        var results = await GetResultsAsync<NhtsaMakeResult>("getallmakes?format=json", cancellationToken);
        return results.Select(r => new Make(r.MakeId, r.MakeName)).ToList();
    }

    public async Task<IReadOnlyList<VehicleType>> GetVehicleTypesForMakeAsync(int makeId, CancellationToken cancellationToken)
    {
        var results = await GetResultsAsync<NhtsaVehicleTypeResult>(
            $"GetVehicleTypesForMakeId/{makeId}?format=json", cancellationToken);
        return results.Select(r => new VehicleType(r.VehicleTypeId, r.VehicleTypeName)).ToList();
    }

    public async Task<IReadOnlyList<Model>> GetModelsAsync(
        int makeId, int year, string vehicleType, CancellationToken cancellationToken)
    {
        var path = $"GetModelsForMakeIdYear/makeId/{makeId}/modelyear/{year}" +
                   $"/vehicletype/{Uri.EscapeDataString(vehicleType)}?format=json";
        var results = await GetResultsAsync<NhtsaModelResult>(path, cancellationToken);
        return results.Select(r => new Model(r.ModelId, r.ModelName)).ToList();
    }

    private async Task<List<T>> GetResultsAsync<T>(string relativeUrl, CancellationToken cancellationToken)
    {
        try
        {
            var envelope = await httpClient.GetFromJsonAsync<NhtsaEnvelope<T>>(relativeUrl, cancellationToken);
            return envelope?.Results ?? [];
        }
        catch (Exception ex) when (IsTransportFailure(ex, cancellationToken))
        {
            logger.LogError(ex, "NHTSA request to {RelativeUrl} failed", relativeUrl);
            throw new NhtsaDataUnavailableException("Vehicle data provider is temporarily unavailable.", ex);
        }
        catch (JsonException ex)
        {
            logger.LogError(ex, "NHTSA response from {RelativeUrl} could not be parsed", relativeUrl);
            throw new NhtsaDataUnavailableException("Vehicle data provider returned an unexpected response.", ex);
        }
    }

    private static bool IsTransportFailure(Exception ex, CancellationToken cancellationToken) =>
        (ex is HttpRequestException or TaskCanceledException or TimeoutException)
        && !cancellationToken.IsCancellationRequested;
}
