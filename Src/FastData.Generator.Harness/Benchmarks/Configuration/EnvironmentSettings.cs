namespace Genbox.FastData.Generator.Harness.Benchmarks.Configuration;

internal sealed class EnvironmentSettings
{
    public bool ManagePowerPlan { get; set; } = true;
    public Guid PowerPlan { get; set; } = new Guid("e9a42b02-d5df-448d-aa00-03f14749eb61");
}