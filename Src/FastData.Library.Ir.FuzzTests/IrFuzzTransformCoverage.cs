using System.Buffers.Binary;
using Genbox.FastData.Library.Ir.Building;
using Genbox.FastData.Library.Ir.Model;
using Genbox.FastData.Library.Ir.Model.Abstracts;
using Genbox.FastData.Library.Ir.Model.Enums;
using Genbox.FastData.Library.Ir.Optimization;

namespace Genbox.FastData.Library.Ir.Tests;

internal static class IrFuzzTransformCoverage
{
    internal static void Run(int seed)
    {
        Random random = new Random(seed);
        Span<byte> bytes = stackalloc byte[8];

        foreach (IrType type in new[] { IrType.U8, IrType.U16, IrType.U32, IrType.U64, IrType.I8, IrType.I16, IrType.I32, IrType.I64 })
        {
            random.NextBytes(bytes);
            ulong bits = BinaryPrimitives.ReadUInt64LittleEndian(bytes);
            ulong mask = type.BitWidth == 64 ? ulong.MaxValue : (1UL << type.BitWidth) - 1;
            ulong payloadBits = bits & mask;
            if (payloadBits == 0 || payloadBits == mask)
                payloadBits = 1;

            IrVariableId parameter = new IrVariableId(0, type);
            IrExpression payload = IrFactory.Xor(IrFactory.Read(parameter), IrFactory.IntegerBits(type, payloadBits));
            IrFunction before = new IrFunction("TransformCoverage", type, [new IrVariable("input", type)], [],
                IrFactory.Block(IrFactory.Return(IrFactory.Add(payload, IrFactory.IntegerBits(type, 0)))));

            IrFunction once = IrOptimizer.Optimize(before);
            IrFunction twice = IrOptimizer.Optimize(once);

            // Inspect a live transformation, rather than allocation identity or
            // diagnostic text (which may deliberately omit a large expression).
            Assert.IsType<IrBinaryExpression>(Assert.IsType<IrReturnStatement>(before.Body.Statements[0]).Value);

            foreach (IrFunction function in new[] { once, twice })
            {
                IrBinaryExpression result = Assert.IsType<IrBinaryExpression>(Assert.IsType<IrReturnStatement>(function.Body.Statements[0]).Value);
                Assert.Equal(BinaryOperation.ExclusiveOr, result.Operation);
                IrSmtVerifier.AssertEquivalent(before, function);
            }

            IrLiteral[][] cases = new[] { 0UL, 1UL, mask, 0x8000000000000001UL & mask, bits & mask, (bits ^ (1UL << (type.BitWidth - 1))) & mask }
                                  .Select(value => new[] { IrFactory.IntegerBits(type, value) }).ToArray();

            foreach (IrFunction function in new[] { before, once, twice })
                IrSmtVerifier.AssertMatchesInterpreterCases(new IrProgram([function]), new IrFunctionId(0, type), cases);
        }
    }
}