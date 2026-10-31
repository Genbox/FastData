using System.Numerics;

namespace Genbox.FastData.Generators.Helpers;

/// <summary>Generation-time integer coordinates and fixed-point coefficients for numeric prediction.</summary>
public static class NumericPrediction
{
    /// <summary>Maps a typed numeric key to its unsigned prediction coordinate.</summary>
    public static ulong Coordinate<T>(T value) where T : INumber<T>
    {
        if (typeof(T) == typeof(float))
        {
            uint bits = T.IsZero(value) ? 0 : BitConverter.SingleToUInt32Bits(float.CreateChecked(value));
            return (bits & 0x80000000U) != 0 ? ~bits : bits ^ 0x80000000U;
        }

        if (typeof(T) == typeof(double))
        {
            ulong bits = T.IsZero(value) ? 0 : BitConverter.DoubleToUInt64Bits(double.CreateChecked(value));
            return (bits & 0x8000000000000000UL) != 0 ? ~bits : bits ^ 0x8000000000000000UL;
        }

        return ulong.CreateTruncating(value);
    }

    /// <summary>Returns the fixed normalization shift for an interpolation range.</summary>
    public static int Shift(ulong range)
    {
        int shift = 0;

        while (range > uint.MaxValue)
        {
            range >>= 1;
            shift++;
        }

        return shift;
    }

    /// <summary>Encodes a slope in [0, 1] as a Q0.64 coefficient. One rounds down to the largest coefficient.</summary>
    public static ulong Coefficient(float slope) => slope >= 1 ? ulong.MaxValue : (ulong)(slope * 18446744073709551616d);

    internal static T FloatingKey<T>(ulong coordinate) where T : INumber<T>
    {
        if (typeof(T) == typeof(float))
        {
            uint value = unchecked((uint)coordinate);
            uint bits = (value & 0x80000000U) != 0 ? value ^ 0x80000000U : ~value;
            return T.CreateTruncating(BitConverter.UInt32BitsToSingle(bits));
        }

        ulong raw = (coordinate & 0x8000000000000000UL) != 0 ? coordinate ^ 0x8000000000000000UL : ~coordinate;
        return T.CreateTruncating(BitConverter.UInt64BitsToDouble(raw));
    }
}