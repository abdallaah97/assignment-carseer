using System.Net;
using System.Net.Http.Json;
using Carseer.Api.Tests.TestSupport;
using Carseer.Application.Dtos;

namespace Carseer.Api.Tests;

public sealed class ModelsControllerTests : IClassFixture<CarseerApiFactory>
{
    private readonly HttpClient _client;

    public ModelsControllerTests(CarseerApiFactory factory)
    {
        _client = factory.CreateClient();
    }

    [Fact]
    public async Task GetModels_ReturnsMappedModels_WhenNhtsaReturnsData()
    {
        var response = await _client.GetAsync("/api/models?makeId=474&year=2015&vehicleType=Sedan");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var models = await response.Content.ReadFromJsonAsync<List<ModelDto>>();
        Assert.NotNull(models);
        Assert.Single(models);
        Assert.Equal("3 Series", models[0].Name);
    }

    [Fact]
    public async Task GetModels_ReturnsEmptyArray_WhenNhtsaReturnsZeroCount()
    {
        var response = await _client.GetAsync("/api/models?makeId=999&year=2015&vehicleType=Sedan");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var models = await response.Content.ReadFromJsonAsync<List<ModelDto>>();
        Assert.NotNull(models);
        Assert.Empty(models);
    }

    [Fact]
    public async Task GetModels_ReturnsBadRequest_WhenYearIsOutOfRange()
    {
        var response = await _client.GetAsync("/api/models?makeId=474&year=1500&vehicleType=Sedan");

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task GetModels_ReturnsBadGateway_WhenNhtsaTransportFails()
    {
        var response = await _client.GetAsync("/api/models?makeId=500&year=2015&vehicleType=Sedan");

        Assert.Equal(HttpStatusCode.BadGateway, response.StatusCode);
    }
}
