using Carseer.Application.Interfaces;
using Microsoft.AspNetCore.Mvc;

namespace Carseer.Api.Controllers;

[ApiController]
[Route("api/makes")]
public sealed class MakesController(IVehicleCatalogService catalog) : ControllerBase
{
    [HttpGet]
    public async Task<IActionResult> GetMakes(CancellationToken cancellationToken)
    {
        var makes = await catalog.GetMakesAsync(cancellationToken);
        Response.Headers.CacheControl = $"public, max-age={CacheDurations.ReferenceDataSeconds}";
        return Ok(makes);
    }

    [HttpGet("{makeId:int}/vehicle-types")]
    public async Task<IActionResult> GetVehicleTypes(int makeId, CancellationToken cancellationToken)
    {
        if (makeId <= 0)
        {
            return Problem(statusCode: StatusCodes.Status400BadRequest, title: "makeId must be a positive integer");
        }

        var types = await catalog.GetVehicleTypesAsync(makeId, cancellationToken);
        Response.Headers.CacheControl = $"public, max-age={CacheDurations.ReferenceDataSeconds}";
        return Ok(types);
    }
}
