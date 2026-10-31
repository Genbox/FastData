using System.Numerics;

namespace Genbox.FastData.Internal;

internal static class NumericType<T> where T : INumber<T>
{
    // Integer division truncates one half to zero. This also covers char without type dispatch.
    internal static bool IsInteger => T.IsZero(T.One / (T.One + T.One));
}