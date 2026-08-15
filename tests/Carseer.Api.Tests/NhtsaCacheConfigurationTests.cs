using Carseer.Api.Tests.TestSupport;
using Carseer.Infrastructure.Nhtsa;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace Carseer.Api.Tests;

public sealed class NhtsaCacheConfigurationTests : IClassFixture<CarseerApiFactory>
{
    private readonly CarseerApiFactory _factory;

    public NhtsaCacheConfigurationTests(CarseerApiFactory factory)
    {
        _factory = factory;
    }

    // Regression: "24:00:00" is 24 days, not 24 hours - hh must be 0-23.
    [Fact]
    public void NhtsaCacheOptions_BindFromAppsettingsJson_ToTheDocumentedDurations()
    {
        using var scope = _factory.Services.CreateScope();
        var options = scope.ServiceProvider.GetRequiredService<IOptions<NhtsaCacheOptions>>().Value;

        Assert.Equal(TimeSpan.FromHours(24), options.ReferenceDataTtl);
        Assert.Equal(TimeSpan.FromHours(12), options.ModelsTtl);
    }
}
