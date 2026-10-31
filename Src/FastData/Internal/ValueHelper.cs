using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace Genbox.FastData.Internal;

internal static class ValueHelper
{
    internal static void GetIntegerMinMax<TKey>(ReadOnlySpan<TKey> keys, out TKey min, out TKey max) where TKey : unmanaged, INumber<TKey>
    {
        if (typeof(TKey) == typeof(char))
        {
            GetIntegerMinMax(MemoryMarshal.Cast<TKey, ushort>(keys), out ushort minimum, out ushort maximum);
            min = TKey.CreateTruncating(minimum);
            max = TKey.CreateTruncating(maximum);
            return;
        }

        int length = keys.Length;
        int vectorSize = Vector<TKey>.Count;

        if (!Vector.IsHardwareAccelerated || length < vectorSize * 2)
        {
            GetMinMaxScalar(keys, out min, out max);
            return;
        }

        ref TKey keysRef = ref MemoryMarshal.GetReference(keys);

        Vector<TKey> min0 = LoadVector(ref keysRef, 0);
        Vector<TKey> max0 = min0;

        Vector<TKey> min1 = LoadVector(ref keysRef, vectorSize);
        Vector<TKey> max1 = min1;

        int i = vectorSize * 2;
        int step = vectorSize * 2;

        for (; i <= length - step; i += step)
        {
            Vector<TKey> v0 = LoadVector(ref keysRef, i);
            Vector<TKey> v1 = LoadVector(ref keysRef, i + vectorSize);

            min0 = Vector.Min(min0, v0);
            max0 = Vector.Max(max0, v0);

            min1 = Vector.Min(min1, v1);
            max1 = Vector.Max(max1, v1);
        }

        Vector<TKey> minVector = Vector.Min(min0, min1);
        Vector<TKey> maxVector = Vector.Max(max0, max1);

        for (; i <= length - vectorSize; i += vectorSize)
        {
            Vector<TKey> v = LoadVector(ref keysRef, i);

            minVector = Vector.Min(minVector, v);
            maxVector = Vector.Max(maxVector, v);
        }

        if (i < length)
        {
            Vector<TKey> tail = LoadVector(ref keysRef, length - vectorSize);

            minVector = Vector.Min(minVector, tail);
            maxVector = Vector.Max(maxVector, tail);
        }

        TKey localMin = minVector[0];
        TKey localMax = maxVector[0];

        for (int j = 1; j < vectorSize; j++)
        {
            localMin = TKey.Min(localMin, minVector[j]);
            localMax = TKey.Max(localMax, maxVector[j]);
        }

        min = localMin;
        max = localMax;

        static void GetMinMaxScalar(ReadOnlySpan<TKey> keys, out TKey min, out TKey max)
        {
            ref TKey keysRef = ref MemoryMarshal.GetReference(keys);
            min = keysRef;
            max = keysRef;

            for (int i = 1; i < keys.Length; i++)
            {
                TKey key = Unsafe.Add(ref keysRef, i);

                min = TKey.Min(min, key);
                max = TKey.Max(max, key);
            }
        }
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static Vector<T> LoadVector<T>(ref T source, int elementOffset) where T : struct => Unsafe.ReadUnaligned<Vector<T>>(ref Unsafe.As<T, byte>(ref Unsafe.Add(ref source, elementOffset)));
}