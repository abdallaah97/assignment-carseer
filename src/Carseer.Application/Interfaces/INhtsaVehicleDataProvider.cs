using Carseer.Domain.Entities;

namespace Carseer.Application.Interfaces;

public interface INhtsaVehicleDataProvider
{
    Task<IReadOnlyList<Make>> GetMakesAsync(CancellationToken cancellationToken);

    Task<IReadOnlyList<VehicleType>> GetVehicleTypesForMakeAsync(int makeId, CancellationToken cancellationToken);

    Task<IReadOnlyList<Model>> GetModelsAsync(
        int makeId, int year, string vehicleType, CancellationToken cancellationToken);
}
