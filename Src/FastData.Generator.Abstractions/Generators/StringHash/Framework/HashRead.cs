using System.Reflection;
using Genbox.FastData.Library.Ir.Model;

namespace Genbox.FastData.Generators.StringHash.Framework;

/// <summary>The shared standalone hash read definitions, in function-ID order.</summary>
internal sealed class HashRead
{
    private static readonly HashRead[] _reads =
    [
        new HashRead(0, 1, GeneratorFunction.ReadU8, IrType.U32),
        new HashRead(1, 2, GeneratorFunction.ReadU16, IrType.U32),
        new HashRead(2, 4, GeneratorFunction.ReadU32, IrType.U32),
        new HashRead(3, 8, GeneratorFunction.ReadU64, IrType.U64)
    ];

    private HashRead(int id, int size, GeneratorFunction function, IrType returnType)
    {
        Id = new IrFunctionId(id, returnType);
        Function = function;
        Name = $"Read{size * 8}";
        Declaration = new IrExternalFunction($"fastdata.hash.read.u{size * 8}", new IrFunctionSignature(returnType, [IrType.ArrayOf(IrType.U8), IrType.I32]));
    }

    internal IrFunctionId Id { get; }
    internal GeneratorFunction Function { get; }
    internal string Name { get; }
    internal IrExternalFunction Declaration { get; }
    internal static int Count => _reads.Length;
    internal static IEnumerable<IrExternalFunction> Declarations => _reads.Select(read => read.Declaration);

    // Reflection is needed only for compilation, not for constructing candidates.
    internal MethodInfo Method => Methods.Reads[Id.Value];
    internal static HashRead FromId(IrFunctionId id) => _reads[id.Value];
    internal static HashRead FromSize(int size) => _reads[size switch { 1 => 0, 2 => 1, 4 => 2, 8 => 3, _ => throw new InvalidOperationException("Invalid read size") }];

    private static class Methods
    {
        internal static readonly MethodInfo[] Reads = _reads.Select(read => typeof(GeneratorFunctions).GetMethod(read.Function.ToString(), BindingFlags.Public | BindingFlags.Static | BindingFlags.DeclaredOnly, [typeof(byte[]), typeof(int)])!).ToArray();
    }
}