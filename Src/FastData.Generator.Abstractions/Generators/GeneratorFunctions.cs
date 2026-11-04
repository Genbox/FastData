using System.Buffers.Binary;

namespace Genbox.FastData.Generators;

/// <summary>Provides runtime equivalents of helper functions emitted by code generators.</summary>
public static class GeneratorFunctions
{
    /// <summary>Reads an unsigned byte at an offset.</summary>
    /// <param name="ptr">The source buffer.</param>
    /// <param name="offset">The byte offset.</param>
    /// <returns>The value.</returns>
    public static uint ReadU8(byte[] ptr, int offset) => ptr[offset];

    /// <summary>Reads an unaligned unsigned 16-bit value at an offset.</summary>
    /// <param name="ptr">The source buffer.</param>
    /// <param name="offset">The byte offset.</param>
    /// <returns>The value.</returns>
    public static uint ReadU16(byte[] ptr, int offset) => BinaryPrimitives.ReadUInt16LittleEndian(ptr.AsSpan(offset));

    /// <summary>Reads an unaligned unsigned 32-bit value at an offset.</summary>
    /// <param name="ptr">The source buffer.</param>
    /// <param name="offset">The byte offset.</param>
    /// <returns>The value.</returns>
    public static uint ReadU32(byte[] ptr, int offset) => BinaryPrimitives.ReadUInt32LittleEndian(ptr.AsSpan(offset));

    /// <summary>Reads an unaligned unsigned 64-bit value at an offset.</summary>
    /// <param name="ptr">The source buffer.</param>
    /// <param name="offset">The byte offset.</param>
    /// <returns>The value.</returns>
    public static ulong ReadU64(byte[] ptr, int offset) => BinaryPrimitives.ReadUInt64LittleEndian(ptr.AsSpan(offset));
}