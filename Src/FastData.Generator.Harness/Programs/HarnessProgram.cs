using Genbox.FastData.Generator.Prepared;

namespace Genbox.FastData.Generator.Harness.Programs;

internal sealed class HarnessProgram
{
    public List<PreparedData> Data { get; } = [];
    public List<PreparedFunction> Functions { get; } = [];
}