using System.Runtime.InteropServices;
using Genbox.FastData.Generator.Harness.Benchmarks.Configuration;

namespace Genbox.FastData.Generator.Harness.Benchmarks.Environment;

internal sealed class RunEnvironment : IDisposable
{
    private readonly WindowsPowerPlanState? _powerPlanState;

    private bool _disposed;

    private RunEnvironment(WindowsPowerPlanState? powerPlanState)
    {
        _powerPlanState = powerPlanState;
    }

    public void Dispose()
    {
        if (_disposed)
            return;

        _disposed = true;

        try
        {
            if (_powerPlanState is {} powerPlanState)
            {
                WindowsPowerPlan.Restore(powerPlanState);
                ConsoleOutput.WriteInfo("Benchmark restored", $"Power plan: {WindowsPowerPlan.FormatScheme(powerPlanState.PreviousPowerScheme)}; Processor AC: min: {powerPlanState.PreviousProcessorMinAc}%, max: {powerPlanState.PreviousProcessorMaxAc}%");
            }
        }
        catch (Exception ex)
        {
            ConsoleOutput.WriteError("Failed to restore benchmark environment: " + ex.Message);
        }
    }

    public static RunEnvironment Apply(EnvironmentSettings settings, (string Label, string Value)[] extraRows, (string Label, string Value) cpuRow)
    {
        List<(string Label, string Value)> rows =
        [
            ("OS", RuntimeInformation.OSDescription),
            ("CPU", System.Environment.ProcessorCount == 1 ? "1 logical processor" : System.Environment.ProcessorCount + " logical processors")
        ];

        WindowsPowerPlanState? state = null;

        if (WindowsPowerPlan.IsSupported && settings.ManagePowerPlan)
        {
            WindowsPowerPlanState applied = WindowsPowerPlan.Apply(settings.PowerPlan);
            rows.Add(("Power plan", applied.PowerPlanDisplay));
            rows.Add(("Processor AC", applied.ProcessorAcDisplay));
            state = applied;
        }
        else
            rows.Add(("Power plan", "unchanged"));

        rows.Add(cpuRow);
        rows.AddRange(extraRows);
        ConsoleOutput.WriteBenchmarkSetup(rows.ToArray());
        return new RunEnvironment(state);
    }
}