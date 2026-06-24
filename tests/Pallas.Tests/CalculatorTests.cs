using Pallas;

namespace Pallas.Tests;

public class CalculatorTests
{
    [Fact]
    public void DetermineCompliance_ShouldReturnCompliant_WhenScoreIsHigh()
    {
        var calculator = new EnergyCalculator();

        string result = calculator.DetermineCompliance(85.5);

        Assert.Equal("Compliant (High Efficiency)", result);
    }

    [Theory]
    [InlineData(70.0, "Conditional (Needs Upgrades)")]
    [InlineData(45.0, "Non-Compliant (Fails Standard)")]
    public void DetermineCompliance_ShouldReturnCorrectStatus_ForVariousScores(double score, string expectedStatus)
    {
        var calculator = new EnergyCalculator();

        string result = calculator.DetermineCompliance(score);

        Assert.Equal(expectedStatus, result);
    }
}
