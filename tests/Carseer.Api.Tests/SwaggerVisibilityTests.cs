using System.Net;
using Carseer.Api.Tests.TestSupport;
using Microsoft.AspNetCore.Hosting;

namespace Carseer.Api.Tests;

public sealed class SwaggerVisibilityTests
{
    [Fact]
    public async Task Swagger_IsAvailable_InDevelopment()
    {
        await using var factory = new CarseerApiFactory().WithWebHostBuilder(b => b.UseEnvironment("Development"));
        var client = factory.CreateClient();

        var response = await client.GetAsync("/swagger/v1/swagger.json");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("application/json", response.Content.Headers.ContentType?.MediaType);
    }

    [Fact]
    public async Task Swagger_IsAvailable_InStaging()
    {
        await using var factory = new CarseerApiFactory().WithWebHostBuilder(b => b.UseEnvironment("Staging"));
        var client = factory.CreateClient();

        var response = await client.GetAsync("/swagger/v1/swagger.json");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("application/json", response.Content.Headers.ContentType?.MediaType);
    }

    [Fact]
    public async Task Swagger_IsUnavailable_InProduction()
    {
        await using var factory = new CarseerApiFactory().WithWebHostBuilder(b => b.UseEnvironment("Production"));
        var client = factory.CreateClient();

        var response = await client.GetAsync("/swagger/v1/swagger.json");

        Assert.NotEqual("application/json", response.Content.Headers.ContentType?.MediaType);
    }
}
