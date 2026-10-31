using System.Buffers;
using System.Text;

namespace Genbox.FastData.Library.Import.Benchmarks.Code;

internal static class BenchmarkSequences
{
    /// <summary>Encodes each value as one line, optionally split into two segments to exercise the coalescing path.</summary>
    internal static ReadOnlySequence<byte>[] Create(IReadOnlyList<string> values, bool segmented)
    {
        ReadOnlySequence<byte>[] lines = new ReadOnlySequence<byte>[values.Count];

        for (int i = 0; i < lines.Length; i++)
        {
            byte[] bytes = Encoding.UTF8.GetBytes(values[i]);

            if (segmented)
            {
                int split = bytes.Length / 2;
                BufferSegment first = new BufferSegment(bytes.AsMemory(0, split));
                BufferSegment last = new BufferSegment(bytes.AsMemory(split));
                first.Append(last);
                lines[i] = new ReadOnlySequence<byte>(first, 0, last, last.Memory.Length);
            }
            else
                lines[i] = new ReadOnlySequence<byte>(bytes);
        }

        return lines;
    }

    private sealed class BufferSegment : ReadOnlySequenceSegment<byte>
    {
        internal BufferSegment(ReadOnlyMemory<byte> memory)
        {
            Memory = memory;
        }

        internal void Append(BufferSegment next)
        {
            next.RunningIndex = RunningIndex + Memory.Length;
            Next = next;
        }
    }
}