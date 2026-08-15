using System.Net;
using System.Text;

namespace Carseer.Infrastructure.Tests.TestSupport;

public sealed class CountingNhtsaHttpMessageHandler : HttpMessageHandler
{
    private int _callCount;

    public int CallCount => _callCount;

    public TimeSpan Delay { get; set; } = TimeSpan.Zero;

    protected override async Task<HttpResponseMessage> SendAsync(
        HttpRequestMessage request, CancellationToken cancellationToken)
    {
        Interlocked.Increment(ref _callCount);

        if (Delay > TimeSpan.Zero)
        {
            await Task.Delay(Delay, cancellationToken);
        }

        var path = request.RequestUri!.AbsolutePath;
        var json = path switch
        {
            _ when path.Contains("getallmakes", StringComparison.OrdinalIgnoreCase) =>
                """{"Count":1,"Results":[{"Make_ID":1,"Make_Name":"TEST MAKE"}]}""",
            _ when path.Contains("GetVehicleTypesForMakeId", StringComparison.OrdinalIgnoreCase) =>
                """{"Count":1,"Results":[{"MakeId":1,"MakeName":"TEST","VehicleTypeId":2,"VehicleTypeName":"Passenger Car"}]}""",
            _ when path.Contains("GetModelsForMakeIdYear", StringComparison.OrdinalIgnoreCase) =>
                """{"Count":1,"Results":[{"Make_ID":1,"Make_Name":"TEST","Model_ID":9,"Model_Name":"TEST MODEL"}]}""",
            _ => """{"Count":0,"Results":[]}""",
        };

        return new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent(json, Encoding.UTF8, "application/json"),
        };
    }
}
