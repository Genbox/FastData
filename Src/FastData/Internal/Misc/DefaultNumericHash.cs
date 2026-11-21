using System.Numerics;
using System.Runtime.CompilerServices;

namespace Genbox.FastData.Internal.Misc;

internal readonly struct DefaultNumericHash : INumericHash
{
    internal static string GetName(Type type) => Type.GetTypeCode(type) switch
    {
        TypeCode.Single or TypeCode.Double => "Default floating-point bit pattern",
        _ => "Default identity"
    };

    // Count the identity conversion, bit reinterpretation calls and optional zero/NaN normalization.
    // These are static operations, independent of the target language's emitted instructions.
    internal static int GetHashInstructionCount(Type type, bool hasZero) => Type.GetTypeCode(type) switch
    {
        TypeCode.Single => 3 + (hasZero ? 7 : 0),
        TypeCode.Double => 2 + (hasZero ? 7 : 0),
        _ => 1
    };

    public static ulong Hash(ulong value) => value;

    // Converting an integral key to ulong preserves intervals within each side of zero.
    internal static bool PreservesKeyRange<T>(T min, T max) where T : INumber<T> => NumericType<T>.IsInteger && T.IsNegative(min) == T.IsNegative(max);

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static ulong Normalize<T>(T value, bool hasZero) where T : INumber<T>
    {
        if (typeof(T) == typeof(float))
            return HashF32(float.CreateChecked(value), hasZero);

        if (typeof(T) == typeof(double))
            return HashF64(double.CreateChecked(value), hasZero);

        return ulong.CreateTruncating(value);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static ulong HashF32(float value, bool hasZero)
    {
        uint bits = BitConverter.SingleToUInt32Bits(value);

        unchecked
        {
            if (hasZero && ((bits - 1) & ~0x8000_0000) >= 0x7F80_0000)
                bits &= 0x7F80_0000;
        }

        return bits;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static ulong HashF64(double value, bool hasZero)
    {
        ulong bits = BitConverter.DoubleToUInt64Bits(value);

        unchecked
        {
            if (hasZero && ((bits - 1) & ~(0x8000_0000_0000_0000)) >= 0x7FF0_0000_0000_0000)
                bits &= 0x7FF0_0000_0000_0000;
        }

        return bits;
    }
}