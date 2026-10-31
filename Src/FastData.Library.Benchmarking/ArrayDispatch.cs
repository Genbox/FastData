namespace Genbox.FastData.Library.Benchmarking;

internal static class ArrayDispatch
{
    // Exact element types distinguish signed and unsigned arrays, which alias in runtime type tests.
    internal static TResult Invoke<TResult>(Array values, IArrayFunc<TResult> func) => Type.GetTypeCode(values.GetType().GetElementType()) switch
    {
        TypeCode.SByte => func.Invoke((sbyte[])values),
        TypeCode.Byte => func.Invoke((byte[])values),
        TypeCode.Int16 => func.Invoke((short[])values),
        TypeCode.UInt16 => func.Invoke((ushort[])values),
        TypeCode.Int32 => func.Invoke((int[])values),
        TypeCode.UInt32 => func.Invoke((uint[])values),
        TypeCode.Int64 => func.Invoke((long[])values),
        TypeCode.UInt64 => func.Invoke((ulong[])values),
        TypeCode.Single => func.Invoke((float[])values),
        TypeCode.Double => func.Invoke((double[])values),
        TypeCode.String => func.Invoke((string[])values),
        _ => throw new NotSupportedException($"{values.GetType().Name} is not a supported analyzer key array.")
    };
}