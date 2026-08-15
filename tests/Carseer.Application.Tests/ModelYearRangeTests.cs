using Carseer.Application.Validation;

namespace Carseer.Application.Tests;

public sealed class ModelYearRangeTests
{
    [Theory]
    [InlineData(1899, false)]
    [InlineData(1900, true)]
    [InlineData(2015, true)]
    [InlineData(3000, false)]
    public void IsValid_EvaluatesBoundariesCorrectly(int year, bool expected)
    {
        Assert.Equal(expected, ModelYearRange.IsValid(year));
    }
}
