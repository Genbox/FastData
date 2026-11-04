namespace Genbox.FastData.Generator.Helpers;

internal static class CapturedArrayStorage
{
    /// <summary>Stores non-negative integral arrays, such as hash association tables, in the smallest unsigned type.</summary>
    internal static Array Reduce(Array array)
    {
        Type element = array.GetType().GetElementType()!;
        if (Type.GetTypeCode(element) is < TypeCode.SByte or > TypeCode.UInt64)
            return array;

        Type storage = IntegralTypeReducer.GetSmallestNonNegativeStorageType(element, array);
        if (storage == element)
            return array;

        return Type.GetTypeCode(storage) switch
        {
            TypeCode.Byte => Convert<byte>(array),
            TypeCode.UInt16 => Convert<ushort>(array),
            TypeCode.UInt32 => Convert<uint>(array),
            _ => array
        };
    }

    private static T[] Convert<T>(Array array)
    {
        T[] converted = new T[array.Length];
        for (int i = 0; i < array.Length; i++)
            converted[i] = (T)IntegralValueConverter.ConvertChecked(array.GetValue(i)!, typeof(T));

        return converted;
    }
}