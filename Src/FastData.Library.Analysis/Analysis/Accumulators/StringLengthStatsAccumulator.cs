using System.Runtime.InteropServices;
using Genbox.FastData.Library.Analysis.Analysis.Stats;

namespace Genbox.FastData.Library.Analysis.Analysis.Accumulators;

/// <summary>Accumulates a sparse length histogram in a <see cref="Dictionary{TKey,TValue}" />, emitted as an array sorted by length.</summary>
internal sealed class StringLengthStatsAccumulator
{
    private readonly Dictionary<long, int> _frequencies = new Dictionary<long, int>();
    private int _count;
    private long _max;
    private long _min = long.MaxValue;
    private long _total;

    public void Update(long length)
    {
        _min = Math.Min(_min, length);
        _max = Math.Max(_max, length);
        _total += length;
        ref int frequency = ref CollectionsMarshal.GetValueRefOrAddDefault(_frequencies, length, out _);
        frequency++;
        _count++;
    }

    public StringLengthStats Complete()
    {
        StringLengthFrequency[] frequencies = new StringLengthFrequency[_frequencies.Count];
        int index = 0;

        foreach ((long length, int frequency) in _frequencies)
            frequencies[index++] = new StringLengthFrequency(length, frequency);

        Array.Sort(frequencies, static (left, right) => left.Length.CompareTo(right.Length));
        return new StringLengthStats(_min, _max, _total, _count, frequencies);
    }
}