namespace Genbox.FastData.Generators.StringHash.Framework;

/// <summary>Describes an IR hash over normalized unsigned 64-bit key bits.</summary>
public sealed class NumericHashInfo(HashProgram program, string name)
{
    public HashProgram Program { get; } = program;
    public int HashInstructionCount => Program.InstructionCount;
    public string Name { get; } = name;
}