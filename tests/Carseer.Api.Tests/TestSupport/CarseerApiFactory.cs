using Carseer.Api.RateLimiting;
using Carseer.Infrastructure.Nhtsa;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Carseer.Api.Tests.TestSupport;

public class CarseerApiFactory : WebApplicationFactory<Program>
{
    protected virtual bool RateLimitingEnabled => false;

    protected virtual void ConfigureTestServices(IServiceCollection services)
    {
    }

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.ConfigureAppConfiguration(config => config.AddInMemoryCollection(
            new Dictionary<string, string?>
            {
                [$"{RateLimitingOptions.SectionName}:Enabled"] = RateLimitingEnabled ? "true" : "false",
            }));

        builder.ConfigureServices(services =>
        {
            services.AddHttpClient<NhtsaApiClient>()
                .ConfigurePrimaryHttpMessageHandler(() => new FakeNhtsaHttpMessageHandler());

            ConfigureTestServices(services);
        });
    }
}
