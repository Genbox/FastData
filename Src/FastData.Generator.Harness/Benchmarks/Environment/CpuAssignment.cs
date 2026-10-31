namespace Genbox.FastData.Generator.Harness.Benchmarks.Environment;

internal readonly record struct CpuAssignment(string CpuSet, (string Label, string Value) Row);