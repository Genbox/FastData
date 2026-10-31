namespace Genbox.FastData.Generator.Harness.Benchmarks.Environment;

internal readonly record struct WindowsPowerPlanState(Guid PreviousPowerScheme, Guid PowerPlan, uint PreviousProcessorMinAc, uint PreviousProcessorMaxAc, string PowerPlanDisplay, string ProcessorAcDisplay);