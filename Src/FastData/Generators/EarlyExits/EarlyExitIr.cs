using System.Numerics;
using Genbox.FastData.Library.Ir.Building;
using Genbox.FastData.Library.Ir.Interop;
using Genbox.FastData.Library.Ir.Model;
using Genbox.FastData.Library.Ir.Model.Abstracts;

namespace Genbox.FastData.Generators.EarlyExits;

using static IrFactory;

/// <summary>Integral early-exit formulas, preserving CLR wrapping arithmetic and shift counts.</summary>
internal static class EarlyExitIr
{
    internal static IrLiteral Constant(object value, IrType type) => IrClrConverter.FromValue(value, type);
    internal static IrExpression SignedSubtract(IrExpression left, IrExpression right) => Convert(left.Type, Subtract(Convert(IrType.UnsignedOf(left.Type), left), Convert(IrType.UnsignedOf(right.Type), right)));

    internal static IrExpression LengthBitmap(IrExpression length, ulong bits) => Equal(And(U64(bits), Bit(SignedSubtract(length, I32(1)))), U64(0));

    internal static IrExpression UnitBitmap(IrExpression unit, ulong low, ulong high)
    {
        IrExpression bit = Bit(Convert(IrType.I32, unit));
        if (low == 0)
            return OrElse(Less(unit, U32(64)), Equal(And(U64(high), bit), U64(0)));

        if (high == 0)
            return OrElse(GreaterOrEqual(unit, U32(64)), Equal(And(U64(low), bit), U64(0)));

        IrExpression highMask = Subtract(U64(0), Convert(IrType.U64, ShiftRight(unit, I32(6))));
        return Equal(Or(And(And(U64(low), bit), Complement(highMask)), And(And(U64(high), bit), highMask)), U64(0));
    }

    internal static IrExpression OutsideRange<T>(IrExpression key, T min, T max) where T : INumber<T>
    {
        if (key.Type.IsFloatingPoint)
            return OrElse(Less(key, Constant(min, key.Type)), Greater(key, Constant(max, key.Type)));

        (IrExpression difference, IrLiteral range) = Range(key, ulong.CreateTruncating(min), unchecked(ulong.CreateTruncating(max) - ulong.CreateTruncating(min)));
        return Greater(difference, range);
    }

    internal static IrExpression InsideRange<T>(IrExpression key, T min, T max) where T : INumber<T>
    {
        if (key.Type.IsFloatingPoint)
            return AndAlso(Greater(key, Constant(min, key.Type)), Less(key, Constant(max, key.Type)));

        ulong size = unchecked(ulong.CreateTruncating(max) - ulong.CreateTruncating(min) - 1);
        if (size == 0)
            return Bool(false);

        (IrExpression difference, IrLiteral range) = Range(key, unchecked(ulong.CreateTruncating(min) + 1), size - 1);
        return LessOrEqual(difference, range);
    }

    internal static IrExpression ValueBitmap(IrExpression key, ulong start, ulong end, ulong bits)
    {
        (IrExpression difference, IrLiteral range) = Range(key, start, unchecked(end - start));
        return AndAlso(LessOrEqual(difference, range), NotEqual(And(U64(bits), Bit(Convert(IrType.I32, difference))), U64(0)));
    }

    internal static IrExpression BitMask(IrExpression key, ulong mask)
    {
        IrType unsigned = key.Type.CharacterKind is {} kind ? IrType.UnitOf(kind) : IrType.UnsignedOf(key.Type);
        return NotEqual(And(Convert(unsigned, key), IntegerBits(unsigned, mask)), IntegerBits(unsigned, 0));
    }

    internal static IrExpression LowByteBitmap(IEarlyExitIrContext context, ulong word0, ulong word1, ulong word2, ulong word3)
    {
        if ((word0 & word1 & word2 & word3) == ulong.MaxValue)
            return Bool(false);

        ReadOnlySpan<ulong> words = stackalloc ulong[] { word0, word1, word2, word3 };
        IrExpression bucket = Convert(IrType.I32, LowByte(context.Key));
        IrExpression wordIndex = Convert(IrType.I32, ShiftRight(Convert(IrType.U32, bucket), I32(6)));
        IrExpression bit = Bit(bucket);
        IrExpression? result = null;

        for (int i = 0; i < words.Length; i++)
        {
            if (words[i] == ulong.MaxValue)
                continue;

            IrExpression branch = AndAlso(Equal(wordIndex, I32(i)), Equal(And(U64(words[i]), bit), U64(0)));
            result = result == null ? branch : OrElse(result, branch);
        }

        return result ?? Bool(false);
    }

    internal static IrExpression? IndexedLowByteBitmap(IrExpression key, ReadOnlySpan<ulong> words)
    {
        // The reference condition already reduces to a constant or a single bucket comparison in these cases.
        int fullWords = words.Count(ulong.MaxValue);
        if (fullWords == 4 || (fullWords == 3 && words.Contains(0UL)))
            return null;

        IrExpression bucket = Convert(IrType.U32, LowByte(key));
        IrExpression index = Convert(IrType.I32, ShiftRight(bucket, I32(6)));
        IrExpression bit = ShiftLeft(U64(1), Convert(IrType.I32, And(bucket, U32(63))));
        return Equal(And(Index(new IrPackedArrayLiteral<ulong>(words.ToArray()), index), bit), U64(0));
    }

    private static IrBinaryExpression Bit(IrExpression shift) => ShiftLeft(U64(1), And(shift, I32(63)));

    private static (IrExpression Difference, IrLiteral Range) Range(IrExpression key, ulong start, ulong range)
    {
        IrType type = key.Type.BitWidth == 64 ? IrType.U64 : IrType.U32;
        return (Subtract(Convert(type, key), IntegerBits(type, start)), IntegerBits(type, range));
    }

    private static IrBinaryExpression LowByte(IrExpression key)
    {
        IrType unsigned = key.Type.CharacterKind is {} kind ? IrType.UnitOf(kind) : IrType.UnsignedOf(key.Type);
        return And(Convert(unsigned, key), IntegerBits(unsigned, 255));
    }
}