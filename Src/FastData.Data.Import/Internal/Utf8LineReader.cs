using System.Buffers;
using System.ComponentModel.DataAnnotations;
using Genbox.FastData.Data.Import.Config;
using Genbox.FastData.Data.Import.Models;
using static Genbox.FastData.Data.Import.Internal.ImportConstants;

namespace Genbox.FastData.Data.Import.Internal;

/// <summary>Frames physical UTF-8 lines without copying retained bytes between pooled buffers.</summary>
internal static class Utf8LineReader
{
    internal static async ValueTask<DataLoaderResult> ReadAsync(Stream stream, Func<ReadOnlySequence<byte>, long, bool> handler, DataLoaderConfig config, CancellationToken token)
    {
        ArgumentNullException.ThrowIfNull(stream);
        ArgumentNullException.ThrowIfNull(config);
        Validator.ValidateObject(config, new ValidationContext(config), validateAllProperties: true);
        if (!stream.CanRead)
            throw new ArgumentException("Stream must be readable.", nameof(stream));

        byte[] buffer = ArrayPool<byte>.Shared.Rent(config.BufferSize);
        BufferSegment? first = null;
        BufferSegment? last = null;
        long retainedLength = 0;
        int start = 0;
        int end = 0;
        long physicalLineCount = 0;
        long valueCount = 0;

        try
        {
            while (true)
            {
                token.ThrowIfCancellationRequested();

                if (buffer.Length - end < config.MinimumReadSize)
                {
                    if (start != end)
                    {
                        // Retain this buffer once; subsequent reads never walk or copy its contents.
                        Append(buffer.AsMemory(start, end - start));

                        // Larger subsequent buffers bound segment overhead without copying earlier bytes.
                        int nextSize = buffer.Length < 64 * 1024 ? buffer.Length * 2 : buffer.Length;
                        buffer = ArrayPool<byte>.Shared.Rent(nextSize);
                    }

                    start = 0;
                    end = 0;
                }

                int scanOffset = end;
                int bytesRead = await stream.ReadAsync(buffer.AsMemory(end), token).ConfigureAwait(false);
                token.ThrowIfCancellationRequested();
                end += bytesRead;

                if (bytesRead == 0)
                {
                    if (retainedLength != 0 || end != start)
                        ProcessLine(buffer.AsMemory(start, end - start));

                    return new DataLoaderResult(physicalLineCount, valueCount);
                }

                while (true)
                {
                    int delimiter = buffer.AsSpan(scanOffset, end - scanOffset).IndexOf(LineFeed);
                    if (delimiter < 0)
                        break;

                    int lineEnd = scanOffset + delimiter;
                    if (!ProcessLine(buffer.AsMemory(start, lineEnd - start)))
                        return new DataLoaderResult(physicalLineCount, valueCount);

                    ReleaseRetained();
                    start = lineEnd + 1;
                    scanOffset = start;
                }

                EnsureLineLength((retainedLength + end) - start - (EndsWithCarriageReturn(buffer.AsMemory(start, end - start)) ? 1 : 0));

                if (start == end)
                {
                    start = 0;
                    end = 0;
                }
            }
        }
        finally
        {
            ReleaseRetained();
            ArrayPool<byte>.Shared.Return(buffer);
        }

        bool ProcessLine(ReadOnlyMemory<byte> fragment)
        {
            bool trimCarriageReturn = EndsWithCarriageReturn(fragment);
            EnsureLineLength((retainedLength + fragment.Length) - (trimCarriageReturn ? 1 : 0));
            ReadOnlySequence<byte> line;

            if (first == null)
                line = new ReadOnlySequence<byte>(fragment);
            else
            {
                Append(fragment);
                line = new ReadOnlySequence<byte>(first, 0, last!, last!.Memory.Length);
            }

            // Trimming can traverse the segments once per completed line, never once per read.
            if (trimCarriageReturn)
                line = line.Slice(0, line.Length - 1);

            physicalLineCount = checked(physicalLineCount + 1);
            if (IsValueLine(line))
                valueCount = checked(valueCount + 1);

            token.ThrowIfCancellationRequested();
            return handler(line, physicalLineCount);
        }

        bool EndsWithCarriageReturn(ReadOnlyMemory<byte> fragment) =>
            !fragment.IsEmpty ? fragment.Span[^1] == CarriageReturn : last != null && last.Memory.Span[^1] == CarriageReturn;

        void Append(ReadOnlyMemory<byte> memory)
        {
            if (memory.IsEmpty)
                return;

            BufferSegment segment = new BufferSegment(buffer, memory);
            if (last == null)
                first = segment;
            else
                last.Append(segment);

            last = segment;
            retainedLength += memory.Length;
        }

        void ReleaseRetained()
        {
            for (BufferSegment? segment = first; segment != null; segment = segment.NextSegment)
            {
                // The final fragment may share the active read buffer with following lines.
                if (!ReferenceEquals(segment.Buffer, buffer))
                    ArrayPool<byte>.Shared.Return(segment.Buffer);
            }

            first = null;
            last = null;
            retainedLength = 0;
        }

        void EnsureLineLength(long length)
        {
            if (length > config.MaximumLineLength)
                throw new InvalidDataException($"Line {physicalLineCount + 1:N0} exceeds the supported limit of {config.MaximumLineLength:N0} bytes.");
        }
    }

    internal static bool IsValueLine(ReadOnlySequence<byte> line) => !line.IsEmpty && line.FirstSpan[0] != (byte)'#';

    // Segments exist only for lines that span read buffers, so they are allocated rather than pooled.
    private sealed class BufferSegment : ReadOnlySequenceSegment<byte>
    {
        internal BufferSegment(byte[] buffer, ReadOnlyMemory<byte> memory)
        {
            Buffer = buffer;
            Memory = memory;
        }

        internal byte[] Buffer { get; }
        internal BufferSegment? NextSegment => (BufferSegment?)Next;

        internal void Append(BufferSegment next)
        {
            next.RunningIndex = RunningIndex + Memory.Length;
            Next = next;
        }
    }
}