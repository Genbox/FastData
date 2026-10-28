using System.Runtime.CompilerServices;
using Genbox.FastData.Generators.StringHash.Framework;

namespace Genbox.FastData.Internal.Misc;

internal static class DefaultNumericHash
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

    internal static NumericHashFunc<T> GetHashFunc<T>(bool hasZero) => Type.GetTypeCode(typeof(T)) switch
    {
        TypeCode.Char => static obj => (char)(object)obj!,
        TypeCode.SByte => static obj => unchecked((ulong)(sbyte)(object)obj!),
        TypeCode.Byte => static obj => (byte)(object)obj!,
        TypeCode.Int16 => static obj => unchecked((ulong)(short)(object)obj!),
        TypeCode.UInt16 => static obj => (ushort)(object)obj!,
        TypeCode.Int32 => static obj => unchecked((ulong)(int)(object)obj!),
        TypeCode.UInt32 => static obj => (uint)(object)obj!,
        TypeCode.Single => obj => HashF32((float)(object)obj!, hasZero),
        TypeCode.Int64 => static obj => unchecked((ulong)(long)(object)obj!), //Use value directly
        TypeCode.UInt64 => static obj => (ulong)(object)obj!, //Use value directly
        TypeCode.Double => obj => HashF64((double)(object)obj!, hasZero), //Does not fold to 32bit
        _ => throw new InvalidOperationException($"Unsupported data type: {typeof(T).Name}")
    };

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static ulong HashF32(float value, bool hasZero)
    {
        uint bits = Unsafe.ReadUnaligned<uint>(ref Unsafe.As<float, byte>(ref value));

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
        ulong bits = Unsafe.ReadUnaligned<ulong>(ref Unsafe.As<double, byte>(ref value));

        unchecked
        {
            if (hasZero && ((bits - 1) & ~(0x8000_0000_0000_0000)) >= 0x7FF0_0000_0000_0000)
                bits &= 0x7FF0_0000_0000_0000;
        }

        return bits;
    }
}