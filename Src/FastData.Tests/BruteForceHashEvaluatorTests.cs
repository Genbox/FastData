using Genbox.FastData.Generators.StringHash.Framework;
using Genbox.FastData.Internal.Analysis.Analyzers;
using Genbox.FastData.Internal.Analysis.Hashing;
using Genbox.FastData.Internal.Enums;
using Genbox.FastData.Internal.Misc;
using Genbox.FastData.Library.Ir.Building;
using ArraySegment = Genbox.FastData.Internal.Misc.ArraySegment;
using HashIr = Genbox.FastData.Internal.Analysis.Hashing.HashIr;

namespace Genbox.FastData.Tests;

public class BruteForceHashEvaluatorTests
{
    public static IEnumerable<object[]> Segments()
    {
        foreach (bool ignoreCase in new[] { false, true })
        {
            foreach (int length in new[] { 0, 1, 2, 3, 4, 7, 8, 15, 16, 31, 32, 33, 47, 63, 64, 65 })
                yield return new object[] { length + 3, 3, -1, false, ignoreCase };

            foreach (int length in new[] { 1, 2, 3, 4, 7, 8, 9, 15, 16, 31, 32, 33 })
            {
                yield return new object[] { 80, 3, length, false, ignoreCase };
                yield return new object[] { 80, 3, length, true, ignoreCase };
            }
        }
    }

    [Theory]
    [MemberData(nameof(Segments))]
    public void Evaluate_SelectedSegment_MatchesGeneratedHash(int inputLength, int offset, int length, bool rightAligned, bool ignoreCase)
    {
        byte[] data = new byte[inputLength + 11];
        for (int i = 0; i < data.Length; i++)
            data[i] = (byte)(((i * 73) + 19) & 255);

        ArraySegment segment = new ArraySegment((uint)offset, length, rightAligned ? Alignment.Right : Alignment.Left);
        Mixer[] mixers =
        [
            static (_, read) => read,
            IrFactory.Add,
            IrFactory.Subtract,
            IrFactory.Multiply,
            IrFactory.Xor,
            static (hash, read) => IrFactory.Xor(IrFactory.Or(IrFactory.ShiftLeft(hash, HashIr.Constant(12)), IrFactory.ShiftRight(hash, HashIr.Constant(52))), read),
            static (hash, read) => IrFactory.Xor(IrFactory.Or(IrFactory.ShiftRight(hash, HashIr.Constant(36)), IrFactory.ShiftLeft(hash, HashIr.Constant(28))), read),
            static (hash, read) => IrFactory.Xor(IrFactory.Xor(hash, IrFactory.ShiftRight(hash, HashIr.Constant(20))), read),
            static (hash, read) => IrFactory.Xor(IrFactory.Add(IrFactory.Or(HashIr.Constant(1UL), hash), IrFactory.Multiply(hash, hash)), read),
            static (hash, read) => IrFactory.Add(IrFactory.Xor(hash, read), HashIr.Constant(7UL))
        ];

        Avalanche[] avalanches =
        [
            static hash => hash,
            static hash => IrFactory.Multiply(hash, HashIr.Constant(0xFF51AFD7ED558CCDUL)),
            static hash => IrFactory.Xor(hash, IrFactory.ShiftRight(hash, HashIr.Constant(36))),
            static hash => IrFactory.Or(hash, HashIr.Constant(0x5555UL))
        ];

        foreach (Mixer mixer in mixers)
        {
            foreach (Avalanche avalanche in avalanches)
            {
                IHashEvaluator evaluator = BruteForceHashEvaluator.CreateFactory(mixer, avalanche, ignoreCase)(segment);
                StringHashFunc generated = IrHashBuilder.Build(segment, mixer, avalanche, ignoreCase).Compile();

                Assert.Equal(generated(data, inputLength), evaluator.Evaluate(data, inputLength));
            }
        }
    }
}