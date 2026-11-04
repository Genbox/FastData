using Genbox.FastData.Library.Ir.Model;
using Genbox.FastData.Library.Ir.Model.Abstracts;

namespace Genbox.FastData.Generators.StringHash.Framework;

/// <summary>A hash function expressed in FastData IR, with immutable captured data.</summary>
/// <remarks>
/// Read calls use function IDs 0 through 3 for little-endian 1/2/4/8-byte reads. The input is encoded bytes and lengths and offsets are byte counts. Declaration collections are transferred to this instance and must not be mutated. Compilation supports the integral hash subset; ToIrProgram
/// validates a standalone program.
/// </remarks>
public sealed class HashProgram(IrFunction function, IReadOnlyList<IrData> data, int nodeCount, int instructionCount)
{
    /// <summary>The hash entry point in <see cref="ToIrProgram" />.</summary>
    public static IrFunctionId EntryPoint { get; } = new IrFunctionId(HashRead.Count, IrType.U64);

    /// <summary>The hash body and its parameter/local declarations.</summary>
    public IrFunction Function { get; } = function;

    /// <summary>Immutable data referenced by the hash.</summary>
    public IReadOnlyList<IrData> Data { get; } = data;

    /// <summary>The number of IR nodes (statements, blocks and expressions, plus the function and its variables), used for candidate fitness.</summary>
    public int NodeCount { get; } = nodeCount;

    /// <summary>The static count of operation nodes (assignments, branches, loops, binary operations, conversions, calls and indexing), with loop bodies counted once.</summary>
    public int InstructionCount { get; } = instructionCount;

    /// <summary>Builds a validated standalone program for IR interpretation or inspection.</summary>
    public IrProgram ToIrProgram()
    {
        List<IrCallable> functions = new List<IrCallable>();
        functions.AddRange(HashRead.Declarations);
        functions.Add(Function);
        return new IrProgram(functions, Data);
    }

    /// <summary>Compiles the string hash directly to IL.</summary>
    public StringHashFunc Compile() => HashCompiler.Compile<StringHashFunc>(this);

    /// <summary>Compiles a two-input mixer directly to IL.</summary>
    internal Func<ulong, ulong, ulong> CompileMixer() => HashCompiler.Compile<Func<ulong, ulong, ulong>>(this);

    /// <summary>Compiles a numeric hash directly to IL.</summary>
    public Func<ulong, ulong> CompileNumeric() => HashCompiler.Compile<Func<ulong, ulong>>(this);
}