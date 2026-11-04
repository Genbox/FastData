using System.Runtime.CompilerServices;
using Genbox.FastData.Generators.StringHash.Framework;
using Genbox.FastData.Internal.Analysis.Hashing;
using Genbox.FastData.Library.Ir.Building;
using Genbox.FastData.Library.Ir.Model;
using Genbox.FastData.Library.Ir.Model.Abstracts;
using JetBrains.Annotations;

namespace Genbox.FastData.Internal.Misc;

using static HashIr;
using static IrFactory;

[NoReorder]
internal readonly struct AvalancheNumericHash : INumericHash
{
    internal static NumericHashInfo Info { get; } = new NumericHashInfo(CreateProgram(), "64-bit avalanche");

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static ulong Hash(ulong value)
    {
        unchecked
        {
            value = (value ^ (value >> 30)) * 0xBF58476D1CE4E5B9UL;
            value = (value ^ (value >> 27)) * 0x94D049BB133111EBUL;
            return value ^ (value >> 31);
        }
    }

    private static HashProgram CreateProgram()
    {
        HashBuildContext context = new HashBuildContext(new IrVariable("hash", IrType.U64));
        IrVariableExpression hash = context.Parameter(0);
        List<IrStatement> statements = new List<IrStatement>();
        IrExpression result = Finalize(context, statements, hash);
        return context.Finish(statements, result);
    }

    internal static IrExpression Finalize(HashBuildContext context, List<IrStatement> statements, IrExpression hash)
    {
        IrVariableExpression mixed = context.Variable(IrType.U64, "mixed");
        statements.Add(Assign(mixed, hash));
        statements.Add(Assign(mixed, Multiply(Xor(mixed, ShiftRight(mixed, Constant(30))), Constant(0xBF58476D1CE4E5B9UL))));
        statements.Add(Assign(mixed, Multiply(Xor(mixed, ShiftRight(mixed, Constant(27))), Constant(0x94D049BB133111EBUL))));
        return Xor(mixed, ShiftRight(mixed, Constant(31)));
    }
}