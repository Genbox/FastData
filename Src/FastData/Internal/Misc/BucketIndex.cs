using System.Numerics;

namespace Genbox.FastData.Internal.Misc;

internal readonly struct BucketIndex
{
    private readonly bool _useMask;
    private readonly uint _divisorOrMask;

    internal BucketIndex(int length)
    {
        _useMask = BitOperations.IsPow2(length);
        _divisorOrMask = _useMask ? (uint)length - 1 : (uint)length;
    }

    internal int Get(ulong hash) => (int)(_useMask ? hash & _divisorOrMask : hash % _divisorOrMask);
}