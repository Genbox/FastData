namespace Genbox.FastData.Generators.StringHash.Framework;

/// <summary>Describes a string hash represented by FastData IR.</summary>
public sealed class StringHashInfo(HashProgram program, string name = "Custom")
{
    public HashProgram Program { get; } = program;
    public string Name { get; } = name;
    public int HashInstructionCount => Program.InstructionCount;

    internal GeneratorFunction UsedFunctions => HashReadFinder.Find(Program);
}