namespace Genbox.FastData.Generator.Harness.Execution;

internal sealed record GeneratedHarness(string Source, int QueryCount, int HitsPerCycle, bool Exact);