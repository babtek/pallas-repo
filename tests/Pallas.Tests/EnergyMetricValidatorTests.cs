using Pallas;

namespace Pallas.Tests;

public class EnergyMetricValidatorTests
{
    [Fact]
    public void Validate_ShouldAccept_CleanMetric()
    {
        var metric = new EnergyMetric
        {
            BuildingName = "North Wing 2",
            EfficiencyScore = 82.5
        };

        var result = EnergyMetricValidator.Validate(metric);

        Assert.True(result.IsValid);
        Assert.Equal("North Wing 2", metric.BuildingName);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("Building<script>")]
    [InlineData("Building\r\nInjected")]
    public void Validate_ShouldReject_UnsafeBuildingNames(string buildingName)
    {
        var metric = new EnergyMetric
        {
            BuildingName = buildingName,
            EfficiencyScore = 75
        };

        var result = EnergyMetricValidator.Validate(metric);

        Assert.False(result.IsValid);
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(101)]
    [InlineData(double.NaN)]
    [InlineData(double.PositiveInfinity)]
    public void Validate_ShouldReject_InvalidScores(double score)
    {
        var metric = new EnergyMetric
        {
            BuildingName = "Main Office",
            EfficiencyScore = score
        };

        var result = EnergyMetricValidator.Validate(metric);

        Assert.False(result.IsValid);
    }

    [Fact]
    public void Validate_ShouldTrim_BuildingName()
    {
        var metric = new EnergyMetric
        {
            BuildingName = "  Main Office  ",
            EfficiencyScore = 75
        };

        var result = EnergyMetricValidator.Validate(metric);

        Assert.True(result.IsValid);
        Assert.Equal("Main Office", metric.BuildingName);
    }
}
