using System.Text.Json.Serialization;

namespace Carseer.Infrastructure.Nhtsa;

internal sealed record NhtsaEnvelope<T>(
    [property: JsonPropertyName("Count")] int Count,
    [property: JsonPropertyName("Results")] List<T>? Results);

internal sealed record NhtsaMakeResult(
    [property: JsonPropertyName("Make_ID")] int MakeId,
    [property: JsonPropertyName("Make_Name")] string MakeName);

internal sealed record NhtsaVehicleTypeResult(
    [property: JsonPropertyName("VehicleTypeId")] int VehicleTypeId,
    [property: JsonPropertyName("VehicleTypeName")] string VehicleTypeName);

internal sealed record NhtsaModelResult(
    [property: JsonPropertyName("Model_ID")] int ModelId,
    [property: JsonPropertyName("Model_Name")] string ModelName);
