using Carseer.Application.Dtos;
using Carseer.Application.Interfaces;

namespace Carseer.Application.Services;

public sealed class VehicleCatalogService(INhtsaVehicleDataProvider provider) : IVehicleCatalogService
{
    public async Task<IReadOnlyList<MakeDto>> GetMakesAsync(CancellationToken cancellationToken)
    {
        var makes = await provider.GetMakesAsync(cancellationToken);
        return makes
            .Select(m => new MakeDto(m.Id, m.Name))
            .OrderBy(m => m.Name, StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    public async Task<IReadOnlyList<VehicleTypeDto>> GetVehicleTypesAsync(int makeId, CancellationToken cancellationToken)
    {
        var types = await provider.GetVehicleTypesForMakeAsync(makeId, cancellationToken);
        return types
            .Select(t => new VehicleTypeDto(t.Id, t.Name))
            .OrderBy(t => t.Name, StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    public async Task<IReadOnlyList<ModelDto>> GetModelsAsync(
        int makeId, int year, string vehicleType, CancellationToken cancellationToken)
    {
        var models = await provider.GetModelsAsync(makeId, year, vehicleType, cancellationToken);
        return models
            .Select(m => new ModelDto(m.Id, m.Name))
            .OrderBy(m => m.Name, StringComparer.OrdinalIgnoreCase)
            .ToList();
    }
}
