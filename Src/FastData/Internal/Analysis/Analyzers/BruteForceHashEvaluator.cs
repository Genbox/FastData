using System.Numerics;
using System.Runtime.CompilerServices;
using Genbox.FastData.Generators;
using Genbox.FastData.Internal.Analysis.Hashing;
using Genbox.FastData.Internal.Enums;
using Genbox.FastData.Internal.Misc;
using Genbox.FastData.Library.Ir.Model;
using Genbox.FastData.Library.Ir.Model.Abstracts;
using Genbox.FastData.Library.Ir.Model.Enums;

namespace Genbox.FastData.Internal.Analysis.Analyzers;

/// <summary>Scores hashes with specialized built-in operators and a compiled fallback for custom expressions.</summary>
internal static class BruteForceHashEvaluator
{
    internal static Func<ArraySegment, IHashEvaluator> CreateFactory(Mixer mixer, Avalanche avalanche, bool ignoreCase)
    {
        Func<ulong, ulong, ulong> mix = CreateMixer(mixer);
        Func<ulong, ulong> finish = CreateAvalanche(avalanche);
        return segment => new Evaluator(segment, mix, finish, ignoreCase);
    }

    private static Func<ulong, ulong, ulong> CreateMixer(Mixer mixer)
    {
        HashBuildContext context = new HashBuildContext(new IrVariable("hash", IrType.U64), new IrVariable("read", IrType.U64));
        IrVariableExpression hashExpr = context.Parameter(0);
        IrVariableExpression readExpr = context.Parameter(1);
        IrExpression expression = mixer(hashExpr, readExpr);

        if (expression == readExpr)
            return static (_, read) => read;

        if (expression is IrBinaryExpression binary && binary.Right == readExpr)
        {
            if (binary.Left == hashExpr)
            {
                switch (binary.Operation)
                {
                    case BinaryOperation.Add:
                        return static (hash, read) => unchecked(hash + read);
                    case BinaryOperation.Subtract:
                        return static (hash, read) => unchecked(hash - read);
                    case BinaryOperation.Multiply:
                        return static (hash, read) => unchecked(hash * read);
                    case BinaryOperation.ExclusiveOr:
                        return static (hash, read) => hash ^ read;
                }
            }

            if (binary.Operation == BinaryOperation.ExclusiveOr)
            {
                if (binary.Left is IrBinaryExpression { Operation: BinaryOperation.Or, Left: IrBinaryExpression left, Right: IrBinaryExpression right }
                    && left.Left == hashExpr && right.Left == hashExpr
                    && left.Right is IrI32Literal { Value: int shift } && right.Right is IrI32Literal { Value: int complement }
                    && shift is > 0 and < 64 && complement == 64 - shift)
                {
                    switch (left.Operation, right.Operation)
                    {
                        case (BinaryOperation.ShiftLeft, BinaryOperation.ShiftRight):
                            return (hash, read) => BitOperations.RotateLeft(hash, shift) ^ read;
                        case (BinaryOperation.ShiftRight, BinaryOperation.ShiftLeft):
                            return (hash, read) => BitOperations.RotateRight(hash, shift) ^ read;
                    }
                }

                if (binary.Left is IrBinaryExpression { Operation: BinaryOperation.ExclusiveOr } xor
                    && xor.Left == hashExpr && TryShift(xor.Right, hashExpr, out int xorShift))
                    return (hash, read) => hash ^ (hash >> xorShift) ^ read;

                if (binary.Left is IrBinaryExpression
                    {
                        Operation: BinaryOperation.Add,
                        Left: IrBinaryExpression { Operation: BinaryOperation.Or, Left: IrU64Literal { Value: 1UL } } or,
                        Right: IrBinaryExpression { Operation: BinaryOperation.Multiply } square
                    }
                    && or.Right == hashExpr && square.Left == hashExpr && square.Right == hashExpr)
                    return static (hash, read) => unchecked((1UL | hash) + (hash * hash)) ^ read;
            }
        }

        return context.Finish([], expression).CompileMixer();
    }

    private static bool TryShift(IrExpression expression, IrVariableExpression hash, out int shift)
    {
        if (expression is IrBinaryExpression { Operation: BinaryOperation.ShiftRight, Right: IrI32Literal { Value: int value } } binary && binary.Left == hash)
        {
            shift = value;
            return true;
        }

        shift = 0;
        return false;
    }

    private static Func<ulong, ulong> CreateAvalanche(Avalanche avalanche)
    {
        HashBuildContext context = new HashBuildContext(new IrVariable("hash", IrType.U64));
        IrVariableExpression hashExpr = context.Parameter(0);
        IrExpression expression = avalanche(hashExpr);
        if (expression == hashExpr)
            return static hash => hash;

        if (expression is IrBinaryExpression { Operation: BinaryOperation.Multiply, Right: IrU64Literal { Value: ulong factor } } multiply && multiply.Left == hashExpr)
            return hash => unchecked(hash * factor);

        if (expression is IrBinaryExpression { Operation: BinaryOperation.ExclusiveOr } xor && xor.Left == hashExpr && TryShift(xor.Right, hashExpr, out int shift))
            return hash => hash ^ (hash >> shift);

        return context.Finish([], expression).CompileNumeric();
    }

    private sealed class Evaluator(ArraySegment segment, Func<ulong, ulong, ulong> mix, Func<ulong, ulong> avalanche, bool ignoreCase) : IHashEvaluator
    {
        private readonly ulong _caseMask = ignoreCase ? 0x2020202020202020UL : 0;
        private readonly bool _isFullTail = segment.Length == -1;
        private readonly bool _isRightAligned = segment.Length != -1 && segment.Alignment == Alignment.Right;

        public int CountCollisions(byte[][] keys, int[] buckets) => HashScoring.Count(keys, buckets, this);

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public ulong Evaluate(byte[] data, int length)
        {
            int remaining = _isFullTail ? length - (int)segment.Offset : segment.Length;
            int offset = _isRightAligned ? length - (int)segment.Offset - segment.Length : (int)segment.Offset;
            ulong hash = 0;

            if (_isFullTail && remaining >= 32)
            {
                ulong v1 = 0;
                ulong v2 = 0;
                ulong v3 = 0;
                ulong v4 = 0;

                do
                {
                    v1 = mix(v1, Read64(data, offset));
                    v2 = mix(v2, Read64(data, offset + 8));
                    v3 = mix(v3, Read64(data, offset + 16));
                    v4 = mix(v4, Read64(data, offset + 24));
                    offset += 32;
                    remaining -= 32;
                } while (remaining >= 32);

                hash = mix(mix(mix(mix(hash, v1), v2), v3), v4);
            }

            while (remaining >= 8)
            {
                hash = mix(hash, Read64(data, offset));
                offset += 8;
                remaining -= 8;
            }

            if ((remaining & 4) != 0)
            {
                hash = mix(hash, GeneratorFunctions.ReadU32(data, offset) | (_caseMask & 0x20202020UL));
                offset += 4;
            }

            if ((remaining & 2) != 0)
            {
                hash = mix(hash, GeneratorFunctions.ReadU16(data, offset) | (_caseMask & 0x2020UL));
                offset += 2;
            }

            if ((remaining & 1) != 0)
                hash = mix(hash, GeneratorFunctions.ReadU8(data, offset) | (_caseMask & 0x20UL));

            return avalanche(hash);
        }

        private ulong Read64(byte[] data, int offset) => GeneratorFunctions.ReadU64(data, offset) | _caseMask;
    }
}