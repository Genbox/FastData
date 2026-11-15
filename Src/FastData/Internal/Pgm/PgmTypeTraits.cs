using System.Numerics;

namespace Genbox.FastData.Internal.Pgm;

internal static class PgmTypeTraits<T> where T : INumber<T>, IMinMaxValue<T>
{
    public static T MaxValue => NumericType<T>.IsInteger ? T.MaxValue : T.CreateChecked(double.PositiveInfinity);

    public static T NextAfter(T value)
    {
        if (NumericType<T>.IsInteger)
            return unchecked(value + T.One);

        if (typeof(T) == typeof(float))
            return T.CreateChecked(float.BitIncrement(float.CreateChecked(value)));

        return T.CreateChecked(double.BitIncrement(double.CreateChecked(value)));
    }

    public static T PreviousValue(T value)
    {
        if (NumericType<T>.IsInteger)
            return unchecked(value - T.One);

        if (typeof(T) == typeof(float))
            return T.CreateChecked(float.BitDecrement(float.CreateChecked(value)));

        return T.CreateChecked(double.BitDecrement(double.CreateChecked(value)));
    }
}