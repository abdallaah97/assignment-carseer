using Carseer.Application.Interfaces;
using Carseer.Application.Services;
using Microsoft.Extensions.DependencyInjection;

namespace Carseer.Application;

public static class DependencyInjection
{
    public static IServiceCollection AddApplication(this IServiceCollection services)
    {
        services.AddScoped<IVehicleCatalogService, VehicleCatalogService>();
        return services;
    }
}
