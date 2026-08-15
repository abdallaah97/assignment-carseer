using Carseer.Application.Interfaces;
using Carseer.Application.Validation;
using Microsoft.AspNetCore.Mvc;

namespace Carseer.Api.Controllers;

[ApiController]
[Route("api/models")]
public sealed class ModelsController(IVehicleCatalogService catalog) : ControllerBase
{
    [HttpGet]
    public async Task<IActionResult> GetModels(
        [FromQuery] int makeId, [FromQuery] int year, [FromQuery] string vehicleType,
        CancellationToken cancellationToken)
    {
        if (makeId <= 0)
        {
            return Problem(statusCode: StatusCodes.Status400BadRequest, title: "makeId must be a positive integer");
        }

        if (!ModelYearRange.IsValid(year))
        {
            return Problem(
                statusCode: StatusCodes.Status400BadRequest,
                title: $"year must be between {ModelYearRange.MinYear} and {ModelYearRange.MaxYear}");
        }

        if (string.IsNullOrWhiteSpace(vehicleType))
        {
            return Problem(statusCode: StatusCodes.Status400BadRequest, title: "vehicleType is required");
        }

        var models = await catalog.GetModelsAsync(makeId, year, vehicleType, cancellationToken);
        Response.Headers.CacheControl = $"public, max-age={CacheDurations.ModelsSeconds}";
        return Ok(models);
    }
}
