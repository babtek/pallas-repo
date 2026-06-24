using Microsoft.EntityFrameworkCore;
using System.Text.RegularExpressions;

namespace Pallas;

// Represents a row in the SQLite energy metrics table.
public class EnergyMetric
{
    public int Id { get; set; }
    public string BuildingName { get; set; } = string.Empty;
    public double EfficiencyScore { get; set; }
}

// Manages the database connection and metric queries.
public class AppDbContext : DbContext
{
    public AppDbContext(DbContextOptions<AppDbContext> options) : base(options) { }

    public DbSet<EnergyMetric> Metrics => Set<EnergyMetric>();
}

// Keeps compliance rules injectable and straightforward to test.
public interface IEnergyCalculator
{
    string DetermineCompliance(double score);
}

public class EnergyCalculator : IEnergyCalculator
{
    public string DetermineCompliance(double score)
    {
        // Simple portfolio-scale calculation logic.
        if (score >= 80) return "Compliant (High Efficiency)";
        if (score >= 60) return "Conditional (Needs Upgrades)";
        return "Non-Compliant (Fails Standard)";
    }
}

public static class EnergyMetricValidator
{
    private static readonly Regex BuildingNameRegex = new(
        @"^[A-Za-z0-9 .,'&()/-]{1,100}$",
        RegexOptions.Compiled | RegexOptions.CultureInvariant,
        TimeSpan.FromMilliseconds(100));

    public static EnergyMetricValidationResult Validate(EnergyMetric metric)
    {
        if (string.IsNullOrWhiteSpace(metric.BuildingName))
        {
            return EnergyMetricValidationResult.Fail("Building name is required.");
        }

        string buildingName = metric.BuildingName.Trim();

        if (buildingName.Length > 100)
        {
            return EnergyMetricValidationResult.Fail("Building name must be 100 characters or fewer.");
        }

        if (buildingName.Any(char.IsControl) || !BuildingNameRegex.IsMatch(buildingName))
        {
            return EnergyMetricValidationResult.Fail("Building name contains unsupported characters.");
        }

        if (double.IsNaN(metric.EfficiencyScore) ||
            double.IsInfinity(metric.EfficiencyScore) ||
            metric.EfficiencyScore < 0 ||
            metric.EfficiencyScore > 100)
        {
            return EnergyMetricValidationResult.Fail("Score must be between 0 and 100.");
        }

        metric.BuildingName = buildingName;
        return EnergyMetricValidationResult.Success();
    }
}

public sealed record EnergyMetricValidationResult(bool IsValid, string ErrorMessage)
{
    public static EnergyMetricValidationResult Success() => new(true, string.Empty);
    public static EnergyMetricValidationResult Fail(string errorMessage) => new(false, errorMessage);
}
