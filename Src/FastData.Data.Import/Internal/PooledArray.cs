using System;
using System.Buffers;
using System.IO;
using System.Runtime.CompilerServices;

namespace Genbox.FastData.Data.Import.Internal;

internal sealed class PooledArray<T> : IDisposable
{
    private T[] _buffer = ArrayPool<T>.Shared.Rent(1024);
    private int _count;

    internal void Add(T value)
    {
        if (_count == _buffer.Length)
        {
            if (_count == Array.MaxLength)
                throw new InvalidDataException($"The file exceeds the supported limit of {Array.MaxLength:N0} values.");

            int capacity = (int)Math.Min((long)_buffer.Length * 2, Array.MaxLength);
            T[] buffer = ArrayPool<T>.Shared.Rent(capacity);
            _buffer.AsSpan(0, _count).CopyTo(buffer);
            ArrayPool<T>.Shared.Return(_buffer, RuntimeHelpers.IsReferenceOrContainsReferences<T>());
            _buffer = buffer;
        }

        _buffer[_count++] = value;
    }

    internal T[] ToArray() => _buffer.AsSpan(0, _count).ToArray();

    public void Dispose()
    {
        ArrayPool<T>.Shared.Return(_buffer, RuntimeHelpers.IsReferenceOrContainsReferences<T>());
        _buffer = [];
    }
}