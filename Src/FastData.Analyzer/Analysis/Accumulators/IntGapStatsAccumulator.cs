using System.Numerics;
using System.Runtime.Intrinsics;
using Genbox.FastData.Analyzer.Analysis.Helpers;
using Genbox.FastData.Analyzer.Analysis.Stats;

namespace Genbox.FastData.Analyzer.Analysis.Accumulators;

/// <summary>Accumulates statistics for the gaps between consecutive sorted integer values in one streaming pass.</summary>
/// <remarks>
/// Moments use exact integer sums (<see cref="UInt128" /> per update, <see cref="BigInteger" /> at completion) instead of floating-point accumulation.
/// Cycle detection keeps the most recent <see cref="AnalysisConstants.MaxGapCyclePeriod" /> gaps in a power-of-two ring buffer and counts
/// lagged matches per period. Each gap is compared with the whole ring using <see cref="Vector256{T}" /> equality, producing a match bitmask.
/// While gaps stay monotonic, lagged matches can only occur within the current constant-gap run, so they are counted arithmetically when the
/// run ends instead of scanning the ring. Delta-bit counts visit only set bits.
/// </remarks>
internal sealed class IntGapStatsAccumulator
{
    private const int MatchCountForFullScan = 4;

    private readonly IntGapEntropyAccumulator _entropyAccumulator = new IntGapEntropyAccumulator();
    private readonly int[] _deltaBitCounts = new int[64];
    private readonly ulong[] _recentGaps = new ulong[AnalysisConstants.MaxGapCyclePeriod];
    private readonly int[] _cycleMatchCounts = new int[AnalysisConstants.MaxGapCyclePeriod - 1];
    private ulong _minGap = ulong.MaxValue;
    private ulong _maxGap;
    private ulong _firstGap;
    private ulong _lastGap;
    private int _currentRepeatedGapRunLength;
    private int _repeatedGapRunCount;
    private int _repeatedGapCount;
    private int _adjacentGapMatchCount;
    private ulong _gapSum;
    private UInt128 _gapSumSquares;
    private int _totalGapCount;
    private int _gapDirection;
    private bool _monotonicGaps = true;

    public void Update(ulong gapSize)
    {
        if (_totalGapCount == 0)
            _firstGap = gapSize;

        UpdateGapBits(gapSize);
        UpdateGapCycles(gapSize);
        UpdateRepeatedGapStats(gapSize);
        _lastGap = gapSize;

        _minGap = Math.Min(_minGap, gapSize);
        _maxGap = Math.Max(_maxGap, gapSize);

        _totalGapCount++;

        // Valid sorted unique 64-bit values bound the gap sum by ulong.MaxValue and the squared-gap sum by gapSum^2.
        _gapSum += gapSize;
        _gapSumSquares += (UInt128)gapSize * gapSize;

        _entropyAccumulator.Update(gapSize);
    }

    public IntGapStats Complete()
    {
        // Finalize active-run counters and assemble immutable statistics from the accumulated summaries.
        (int cycleLength, double cycleMatchRatio) = FindDominantGapCycle();
        (double mean, double m2) = CalculateGapMoments();
        double variance = Math.Max(0.0d, m2 / _totalGapCount);
        (int repeatedGapRunCount, int repeatedGapCount) = GetRepeatedGapTotalsWithActiveRun();
        EntropyStats entropy = _entropyAccumulator.Complete();
        double deltaBitEntropy = MathHelper.CalculateDeltaBitEntropy(_deltaBitCounts, _totalGapCount);
        double adjacentGapMatchRatio = _totalGapCount > 1 ? _adjacentGapMatchCount / (double)(_totalGapCount - 1) : 0.0d;

        return new IntGapStats(_minGap, _maxGap, _firstGap, _lastGap, mean, variance, _totalGapCount, entropy, deltaBitEntropy, _deltaBitCounts, repeatedGapRunCount, repeatedGapCount, cycleLength, cycleMatchRatio, adjacentGapMatchRatio);
    }

    private void UpdateGapCycles(ulong gapSize)
    {
        // Count, for each candidate period, how often a gap repeats the gap one period earlier. A repeating
        // cycle of length p makes every gap match at period p once the ring buffer has filled.
        const int indexMask = AnalysisConstants.MaxGapCyclePeriod - 1;
        int gapIndex = _totalGapCount;

        // In a monotonic sequence, a lagged equality can only occur within one constant-gap run.
        // Fold completed runs once; if direction reverses, the ring already contains the full recent history.
        if (_monotonicGaps && gapIndex > 0 && gapSize != _lastGap)
        {
            AccumulateMonotonicRunMatches();
            int direction = gapSize > _lastGap ? 1 : -1;
            if (_gapDirection != 0 && direction != _gapDirection)
                _monotonicGaps = false;
            _gapDirection = direction;
        }

        if (_monotonicGaps)
        {
            _recentGaps[gapIndex & indexMask] = gapSize;
            return;
        }

        int maxPeriod = Math.Min(AnalysisConstants.MaxGapCyclePeriod, gapIndex);
        ulong[] recentGaps = _recentGaps;
        int[] cycleMatchCounts = _cycleMatchCounts;

        // Compare the whole ring at once, then count only the matching lags. Irregular gaps rarely match, so this
        // usually skips the per-period loop entirely. Slot j holds the gap from lag ((gapIndex - j - 1) & mask) + 1.
        uint matches = MatchRecentGaps(recentGaps, gapSize);

        // Repetitive gaps match most lags; a branch-free pass over every period is cheaper than visiting each match.
        if (BitOperations.PopCount(matches) > MatchCountForFullScan)
        {
            for (int period = 2; period <= maxPeriod; period++)
                cycleMatchCounts[period - 2] += recentGaps[(gapIndex - period) & indexMask] == gapSize ? 1 : 0;

            recentGaps[gapIndex & indexMask] = gapSize;
            return;
        }

        while (matches != 0)
        {
            int slot = BitOperations.TrailingZeroCount(matches);
            matches &= matches - 1;
            int period = ((gapIndex - slot - 1) & indexMask) + 1;

            if (period >= 2 && period <= maxPeriod)
                cycleMatchCounts[period - 2]++;
        }

        recentGaps[gapIndex & indexMask] = gapSize;
    }

    private static uint MatchRecentGaps(ulong[] recentGaps, ulong gapSize)
    {
        Vector256<ulong> target = Vector256.Create(gapSize);
        ReadOnlySpan<ulong> ring = recentGaps;
        uint matches = 0;

        for (int i = 0; i < AnalysisConstants.MaxGapCyclePeriod; i += Vector256<ulong>.Count)
            matches |= Vector256.Equals(Vector256.Create(ring.Slice(i)), target).ExtractMostSignificantBits() << i;

        return matches;
    }

    private void AccumulateMonotonicRunMatches()
    {
        int maxPeriod = Math.Min(AnalysisConstants.MaxGapCyclePeriod, _currentRepeatedGapRunLength - 1);
        for (int period = 2; period <= maxPeriod; period++)
            _cycleMatchCounts[period - 2] += _currentRepeatedGapRunLength - period;
    }

    private (int CycleLength, double MatchRatio) FindDominantGapCycle()
    {
        // Choose the shortest credible period with the greatest lagged-match ratio.
        // Period 1 is skipped: gaps matching their direct predecessor describe linear data, not a cycle.
        // Ties prefer the shortest period, since a period-p cycle also matches at every multiple of p.
        int bestPeriod = 0;
        double bestRatio = 0.0d;

        for (int period = 2; period <= AnalysisConstants.MaxGapCyclePeriod; period++)
        {
            // Require at least three full cycles before a period is credible.
            if (_totalGapCount < period * 3)
                break;

            int matches = _cycleMatchCounts[period - 2];
            if (_monotonicGaps)
                matches += Math.Max(0, _currentRepeatedGapRunLength - period);
            double ratio = matches / (double)(_totalGapCount - period);

            if (ratio > bestRatio + AnalysisConstants.NumericalTolerance)
            {
                bestPeriod = period;
                bestRatio = ratio;
            }
        }

        return (bestPeriod, bestRatio);
    }

    private void UpdateGapBits(ulong gap)
    {
        // Iterate only set bits and track one-bit frequency per delta bit position.
        while (gap != 0)
        {
            int bit = (int)ulong.TrailingZeroCount(gap);
            _deltaBitCounts[bit]++;
            gap &= gap - 1UL;
        }
    }

    private void UpdateRepeatedGapStats(ulong gapSize)
    {
        // Retain the active equal-gap run and fold completed runs into final counters.
        if (_totalGapCount == 0)
        {
            _currentRepeatedGapRunLength = 1;
            return;
        }

        if (gapSize == _lastGap)
        {
            _adjacentGapMatchCount++;
            _currentRepeatedGapRunLength++;
            return;
        }

        CloseRepeatedGapRun();
        _currentRepeatedGapRunLength = 1;
    }

    private void CloseRepeatedGapRun() => (_repeatedGapRunCount, _repeatedGapCount) = GetRepeatedGapTotalsWithActiveRun();

    // An equal-gap run counts once it has at least two gaps.
    private (int RunCount, int GapCount) GetRepeatedGapTotalsWithActiveRun()
    {
        if (_currentRepeatedGapRunLength >= 2)
            return (_repeatedGapRunCount + 1, _repeatedGapCount + _currentRepeatedGapRunLength);

        return (_repeatedGapRunCount, _repeatedGapCount);
    }

    private (double Mean, double M2) CalculateGapMoments()
    {
        // Evaluate n*sum(x^2)-sum(x)^2 exactly, then convert only the final centered moments to double.
        BigInteger centeredSumSquaresNumerator = (_totalGapCount * (BigInteger)_gapSumSquares) - ((BigInteger)_gapSum * _gapSum);
        double mean = _gapSum / (double)_totalGapCount;
        double m2 = (double)centeredSumSquaresNumerator / _totalGapCount;
        return (mean, m2);
    }
}