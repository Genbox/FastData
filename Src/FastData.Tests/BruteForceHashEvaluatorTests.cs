using System.Linq.Expressions;
using Genbox.FastData.Generators.StringHash.Framework;
using Genbox.FastData.Internal.Analysis.Analyzers;
using Genbox.FastData.Internal.Analysis.Expressions;
using Genbox.FastData.Internal.Enums;
using Genbox.FastData.Internal.Misc;
using ArraySegment = Genbox.FastData.Internal.Misc.ArraySegment;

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
    public void Evaluate_HashesSelectedBytesLikeGeneratedCode(int inputLength, int offset, int length, bool rightAligned, bool ignoreCase)
    {
        byte[] data = new byte[inputLength + 11];
        for (int i = 0; i < data.Length; i++)
            data[i] = (byte)(((i * 73) + 19) & 255);
        ArraySegment segment = new ArraySegment((uint)offset, length, rightAligned ? Alignment.Right : Alignment.Left);
        Mixer[] mixers =
        [
            static (_, read) => read,
            Expression.Add,
            Expression.Subtract,
            Expression.Multiply,
            Expression.ExclusiveOr,
            static (hash, read) => Expression.ExclusiveOr(Expression.Or(Expression.LeftShift(hash, Expression.Constant(12)), Expression.RightShift(hash, Expression.Constant(52))), read),
            static (hash, read) => Expression.ExclusiveOr(Expression.Or(Expression.RightShift(hash, Expression.Constant(36)), Expression.LeftShift(hash, Expression.Constant(28))), read),
            static (hash, read) => Expression.ExclusiveOr(Expression.ExclusiveOr(hash, Expression.RightShift(hash, Expression.Constant(20))), read),
            static (hash, read) => Expression.ExclusiveOr(Expression.Add(Expression.Or(Expression.Constant(1UL), hash), Expression.Multiply(hash, hash)), read),
            static (hash, read) => Expression.Add(Expression.ExclusiveOr(hash, read), Expression.Constant(7UL))
        ];
        Avalanche[] avalanches =
        [
            static hash => hash,
            static hash => Expression.Multiply(hash, Expression.Constant(0xFF51AFD7ED558CCDUL)),
            static hash => Expression.ExclusiveOr(hash, Expression.RightShift(hash, Expression.Constant(36))),
            static hash => Expression.Or(hash, Expression.Constant(0x5555UL))
        ];

        foreach (Mixer mixer in mixers)
        {
            foreach (Avalanche avalanche in avalanches)
            {
                IHashEvaluator evaluator = BruteForceHashEvaluator.CreateFactory(mixer, avalanche, ignoreCase)(segment);
                StringHashFunc generated = ExpressionHashBuilder.Build([segment], mixer, avalanche, ignoreCase).Compile();

                Assert.Equal(generated(data, inputLength), evaluator.Evaluate(data, inputLength));
            }
        }
    }
}