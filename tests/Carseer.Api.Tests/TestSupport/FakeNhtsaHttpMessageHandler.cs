using System.Net;
using System.Text;

namespace Carseer.Api.Tests.TestSupport;

public sealed class FakeNhtsaHttpMessageHandler : HttpMessageHandler
{
    private const string MakesJson =
        """{"Count":2,"Results":[{"Make_ID":440,"Make_Name":"ASTON MARTIN"},{"Make_ID":441,"Make_Name":"TESLA"}]}""";

    private const string VehicleTypesJson =
        """{"Count":1,"Results":[{"MakeId":448,"MakeName":"HONDA","VehicleTypeId":2,"VehicleTypeName":"Passenger Car"}]}""";

    private const string ModelsJson =
        """{"Count":1,"Results":[{"Make_ID":474,"Make_Name":"BMW","Model_ID":1861,"Model_Name":"3 Series"}]}""";

    private const string EmptyEnvelopeJson = """{"Count":0,"Results":[]}""";

    protected override Task<HttpResponseMessage> SendAsync(
        HttpRequestMessage request, CancellationToken cancellationToken)
    {
        var path = request.RequestUri!.AbsolutePath;

        if (path.Contains("makeId/500/", StringComparison.OrdinalIgnoreCase))
        {
            throw new HttpRequestException("Simulated NHTSA outage");
        }

        var json = path switch
        {
            _ when path.Contains("getallmakes", StringComparison.OrdinalIgnoreCase) => MakesJson,
            _ when path.Contains("GetVehicleTypesForMakeId", StringComparison.OrdinalIgnoreCase) => VehicleTypesJson,
            _ when path.Contains("makeId/999/", StringComparison.OrdinalIgnoreCase) => EmptyEnvelopeJson,
            _ when path.Contains("GetModelsForMakeIdYear", StringComparison.OrdinalIgnoreCase) => ModelsJson,
            _ => EmptyEnvelopeJson,
        };

        var response = new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent(json, Encoding.UTF8, "application/json"),
        };
        return Task.FromResult(response);
    }
}
