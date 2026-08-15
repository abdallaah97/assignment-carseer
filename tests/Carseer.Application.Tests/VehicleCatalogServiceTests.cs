using Carseer.Application.Interfaces;
using Carseer.Application.Services;
using Carseer.Domain.Entities;
using Carseer.Domain.Exceptions;
using Moq;

namespace Carseer.Application.Tests;

public sealed class VehicleCatalogServiceTests
{
    private readonly Mock<INhtsaVehicleDataProvider> _provider = new();
    private readonly VehicleCatalogService _sut;

    public VehicleCatalogServiceTests()
    {
        _sut = new VehicleCatalogService(_provider.Object);
    }

    [Fact]
    public async Task GetMakesAsync_ReturnsEmptyList_WhenProviderReturnsNoResults()
    {
        _provider.Setup(p => p.GetMakesAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync([]);

        var result = await _sut.GetMakesAsync(CancellationToken.None);

        Assert.Empty(result);
    }

    [Fact]
    public async Task GetMakesAsync_MapsAndSortsResultsByName()
    {
        _provider.Setup(p => p.GetMakesAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync([new Make(441, "TESLA"), new Make(440, "ASTON MARTIN")]);

        var result = await _sut.GetMakesAsync(CancellationToken.None);

        Assert.Equal(["ASTON MARTIN", "TESLA"], result.Select(m => m.Name));
    }

    [Fact]
    public async Task GetModelsAsync_PropagatesNhtsaDataUnavailableException()
    {
        _provider.Setup(p => p.GetModelsAsync(474, 2015, "Sedan", It.IsAny<CancellationToken>()))
            .ThrowsAsync(new NhtsaDataUnavailableException("down"));

        await Assert.ThrowsAsync<NhtsaDataUnavailableException>(
            () => _sut.GetModelsAsync(474, 2015, "Sedan", CancellationToken.None));
    }
}
