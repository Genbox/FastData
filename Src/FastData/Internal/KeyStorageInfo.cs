using System.Runtime.CompilerServices;

namespace Genbox.FastData.Internal;

internal readonly record struct KeyStorageInfo(int Size, long PayloadBytes, bool IsEstimate)
{
    internal static KeyStorageInfo Numeric<TKey>() where TKey : unmanaged => new KeyStorageInfo(Unsafe.SizeOf<TKey>(), 0, false);

    internal static KeyStorageInfo Strings(ReadOnlySpan<string> keys)
    {
        long payload = 0;
        foreach (string key in keys)
            payload += key.Length * 2L;

        // Logical generated storage uses eight-byte string references and UTF-16 payloads.
        return new KeyStorageInfo(8, payload, true);
    }
}