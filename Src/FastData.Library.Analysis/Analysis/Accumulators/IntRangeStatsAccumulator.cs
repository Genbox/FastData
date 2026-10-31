using System.Runtime.InteropServices;
using Genbox.FastData.Library.Analysis.Analysis.Helpers;
using Genbox.FastData.Library.Analysis.Analysis.Stats;

namespace Genbox.FastData.Library.Analysis.Analysis.Accumulators;

/// <summary>Run-length encodes sorted keys into maximal runs of consecutive integers.</summary>
/// <remarks>
/// Singleton runs are only counted. Longer runs keep a <see cref="Dictionary{TKey,TValue}" /> of run-length frequencies for entropy, and the
/// variance uses exact <see cref="Int128" /> sums.
/// </remarks>
internal sealed class IntRangeStatsAccumulator
{
    private readonly Dictionary<int, int> _rangeFrequencies = new Dictionary<int, int>();
    private int _currentRangeSize = 1;
    private int _maxRange;
    private int _minRange = int.MaxValue;
    private long _multiValueRangeLengthSum;
    private long _multiValueRangeLengthSumOfSquares;
    private int _singletonRangeCount;
    private int _totalRangeCount;
    private int _valuesInMultiValueRanges;

    public void Update(ulong gap)
    {
        // Gap one extends the current contiguous range; any larger gap starts the next range.
        if (gap == 1)
            _currentRangeSize++;
        else
        {
            AddRange(_currentRangeSize);
            _currentRangeSize = 1;
        }
    }

    private void AddRange(int rangeSize)
    {
        _minRange = Math.Min(_minRange, rangeSize);
        _maxRange = Math.Max(_maxRange, rangeSize);
        _totalRangeCount++;

        if (rangeSize == 1)
        {
            _singletonRangeCount++;
            return;
        }

        _valuesInMultiValueRanges += rangeSize;
        _multiValueRangeLengthSum += rangeSize;
        _multiValueRangeLengthSumOfSquares += (long)rangeSize * rangeSize;

        ref int rangeFrequency = ref CollectionsMarshal.GetValueRefOrAddDefault(_rangeFrequencies, rangeSize, out _);
        rangeFrequency++;
    }

    public IntRangeStats Complete()
    {
        AddRange(_currentRangeSize);
        long rangeLengthSum = _multiValueRangeLengthSum + _singletonRangeCount;
        long rangeLengthSumOfSquares = _multiValueRangeLengthSumOfSquares + _singletonRangeCount;
        double rangeMean = rangeLengthSum / (double)_totalRangeCount;
        Int128 varianceNumerator = ((Int128)_totalRangeCount * rangeLengthSumOfSquares) - ((Int128)rangeLengthSum * rangeLengthSum);
        double variance = double.CreateChecked(varianceNumerator) / ((double)_totalRangeCount * _totalRangeCount);
        double entropy = MathHelper.CalculateEntropy(_rangeFrequencies.Values, _totalRangeCount) + MathHelper.CalculateInformation(_singletonRangeCount, _totalRangeCount);

        return new IntRangeStats(_minRange, _maxRange, rangeMean, variance, _totalRangeCount, entropy, _valuesInMultiValueRanges);
    }
}