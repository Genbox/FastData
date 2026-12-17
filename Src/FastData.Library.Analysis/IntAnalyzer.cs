using System.Diagnostics;
using System.Diagnostics.CodeAnalysis;
using System.Numerics;
using System.Runtime.CompilerServices;
using Genbox.FastData.Library.Analysis.Abstracts;
using Genbox.FastData.Library.Analysis.Accumulators;
using Genbox.FastData.Library.Analysis.Classification;
using Genbox.FastData.Library.Analysis.Helpers;
using Genbox.FastData.Library.Analysis.Modeling;
using Genbox.FastData.Library.Analysis.Modeling.Evidence;
using Genbox.FastData.Library.Analysis.Reports;
using Genbox.FastData.Library.Analysis.Stats;

namespace Genbox.FastData.Library.Analysis;

/// <summary>Analyzes prepared integer key sets.</summary>
/// <typeparam name="T">
/// The integer key type. Supported types are <see langword="sbyte" />, <see langword="byte" />, <see langword="short" />, <see langword="ushort" />, <see langword="int" />,
/// <see langword="uint" />, <see langword="long" />, and <see langword="ulong" />.
/// </typeparam>
/// <remarks>
/// Prepared input is globally sorted ascending, duplicate-free, and contains at least two values. Global ordering is required to measure gaps across segment boundaries.
/// <para>
/// Analysis makes two linear passes. The first streams every accumulator (gaps, runs, bits, distribution buckets, and curve regressions),
/// computing logarithms in fixed-size blocks so they vectorize. The second measures the residuals of the fitted curves and the rank predictor,
/// skipping curves that an <see cref="IntResidualPlan" /> proves are unnecessary or identical to another curve.
/// </para>
/// </remarks>
public sealed class IntAnalyzer<T> : IDataAnalyzer<T, IntSegmentReport<T>> where T : struct, IBinaryInteger<T>
{
    private const int LogBlockLength = 256;

    /// <inheritdoc />
    public IntSegmentReport<T> AnalyzeSegment(ReadOnlyMemory<T> values, int segmentIndex, int startIndex, int length, CancellationToken token)
    {
        ReadOnlySpan<T> allSpan = values.Span;
        IntAnalysisReport<T> report = Analyze(values.Slice(startIndex, length), token);
        ulong? gap = null;
        if (startIndex > 0)
            gap = MathHelper.CalculateRange(allSpan[startIndex - 1], allSpan[startIndex]);

        int endIndex = startIndex + length;
        return new IntSegmentReport<T>(segmentIndex, startIndex, endIndex, gap, report);
    }

    [SuppressMessage("Design", "CA1000:Do not declare static members on generic types", Justification = "The whole-set analysis shares the type parameter of the segment analyzer, and callers pass it as a method group.")]
    public static IntAnalysisReport<T> Analyze(ReadOnlyMemory<T> values, CancellationToken token = default)
    {
        ReadOnlySpan<T> span = values.Span;
        Debug.Assert(span.Length >= 2, "Analysis requires at least two sorted, unique values.");

        int count = span.Length;
        T min = span[0];
        T max = span[^1];
        ulong range = MathHelper.CalculateRange(min, max);
        IntGapStatsAccumulator gapAccumulator = new IntGapStatsAccumulator();
        IntRangeStatsAccumulator rangeAccumulator = new IntRangeStatsAccumulator();
        IntBitStatsAccumulator<T> bitAccumulator = new IntBitStatsAccumulator<T>();
        int distributionBucketCount = Math.Min(AnalysisConstants.DefaultDistributionBucketCount, count);
        IntDistributionStatsAccumulator distributionAccumulator = new IntDistributionStatsAccumulator(distributionBucketCount, range);
        IntCurveAccumulator<T> curveAccumulator = new IntCurveAccumulator<T>(min);
        ulong previousOffset = 0UL;
        Int128 sum = Int128.Zero;

        // Logarithms are computed a block at a time so they can use the vectorized implementation.
        Span<double> logs = stackalloc double[3 * LogBlockLength];
        Span<double> logOffsets = logs[..LogBlockLength];
        Span<double> logIndices = logs.Slice(LogBlockLength, LogBlockLength);
        Span<double> logRawValues = logs[(2 * LogBlockLength)..];

        for (int blockStart = 0; blockStart < count; blockStart += LogBlockLength)
        {
            ReadOnlySpan<T> block = span.Slice(blockStart, Math.Min(LogBlockLength, count - blockStart));
            curveAccumulator.CalculateBlockLogs(block, blockStart, logOffsets[..block.Length], logIndices[..block.Length], logRawValues[..block.Length]);

            for (int j = 0; j < block.Length; j++)
            {
                int i = blockStart + j;
                CancellationHelper.ThrowIfCancellationRequested(i, token);

                T value = block[j];
                ulong offset = MathHelper.CalculateRange(min, value);

                if (i > 0)
                {
                    ulong gap = offset - previousOffset;
                    gapAccumulator.Update(gap);
                    rangeAccumulator.Update(gap);
                }

                double normalizedOffset = offset / (double)range;
                double normalizedIndex = i / (count - 1.0d);
                sum += Int128.CreateChecked(value);

                bitAccumulator.Update(value);
                distributionAccumulator.Update(offset, normalizedOffset, normalizedIndex);
                curveAccumulator.Update(normalizedIndex, normalizedOffset, logOffsets[j], logIndices[j], logRawValues[j]);
                previousOffset = offset;
            }
        }

        IntGapStats gaps = gapAccumulator.Complete();
        double leftMidpoint = MathHelper.CalculateRange(min, span[(count - 1) / 2]) / (double)range;
        double rightMidpoint = MathHelper.CalculateRange(min, span[count / 2]) / (double)range;
        double midpoint = (leftMidpoint + rightMidpoint) * 0.5d;
        IntCurveEvidence curves = curveAccumulator.Snapshot(midpoint);
        (double rankSlope, double rankIntercept) = curveAccumulator.FitRankPrediction();
        (LinearRankModel rankPrediction, IntCurveResiduals residuals) = MeasureResiduals(span, range, in curves, in gaps, rankSlope, rankIntercept, token);

        IntRangeStats ranges = rangeAccumulator.Complete();
        IntDistributionStats distribution = distributionAccumulator.Complete();
        IntBitStats bits = bitAccumulator.Complete();
        IntModelScores scores = IntModelScorer.Score(in curves, in residuals, in gaps, in ranges, distribution, in bits);
        IntStructureClassification structure = IntStructureClassifier.Classify(count, range, in gaps, in ranges, distribution, in bits);
        int middle = count / 2;
        decimal median = decimal.CreateChecked(span[middle]);
        if ((count & 1) == 0)
            median = (decimal.CreateChecked(span[middle - 1]) + median) * 0.5m;

        IntValueStats<T> valueStats = new IntValueStats<T>(min, max, decimal.CreateChecked(sum) / count, median, count);

        return new IntAnalysisReport<T>(range, valueStats, ranges, gaps, distribution, bits, scores.Models, structure, rankPrediction, residuals.Linear, scores.ExponentialResiduals, scores.PowerLawResiduals);
    }

    /// <summary>Measures the rank predictor and every applicable curve's residuals in one pass.</summary>
    /// <remarks>
    /// This runs once per analysis, so on-stack replacement takes over the loop before dynamic PGO collects a useful profile. The resulting
    /// Tier1 code promotes the accumulator structs poorly and runs about three times slower, so the method is optimized on first call instead.
    /// </remarks>
    [MethodImpl(MethodImplOptions.AggressiveOptimization)]
    private static (LinearRankModel RankPrediction, IntCurveResiduals Residuals) MeasureResiduals(ReadOnlySpan<T> span, ulong range, in IntCurveEvidence curves, in IntGapStats gaps, double rankSlope, double rankIntercept, CancellationToken token)
    {
        int count = span.Length;
        T min = span[0];
        IntResidualPlan plan = new IntResidualPlan(min == T.One, min > T.Zero, count, in curves, in gaps);
        IntRegressionEvidence linear = curves.LinearRegression;
        IntRegressionEvidence offsetPowerLaw = curves.OffsetPowerLawRegression;
        IntRegressionEvidence rawPowerLaw = curves.RawPowerLawRegression;
        double normalizedPowerExponent = curves.NormalizedPowerExponent;
        double rawMinimum = double.CreateTruncating(min);

        ExponentialCurve offsetExponentialCurve = new ExponentialCurve(curves.OffsetExponentialSlope);
        ExponentialCurve rawExponentialCurve = new ExponentialCurve(curves.RawExponentialSlope);
        RankPredictionAccumulator rankAccumulator = new RankPredictionAccumulator(count, rankSlope, rankIntercept);
        CurveResidualAccumulator linearResiduals = new CurveResidualAccumulator();
        CurveResidualAccumulator offsetExponentialResiduals = new CurveResidualAccumulator();
        CurveResidualAccumulator rawExponentialResiduals = new CurveResidualAccumulator();
        CurveResidualAccumulator normalizedPowerLawResiduals = new CurveResidualAccumulator();
        CurveResidualAccumulator offsetPowerLawResiduals = new CurveResidualAccumulator();
        CurveResidualAccumulator rawPowerLawResiduals = new CurveResidualAccumulator();

        // Power-law predictions are computed a block at a time so the logarithms and exponentials can use the vectorized implementation.
        Span<double> offsetPowerLawPredictions = stackalloc double[LogBlockLength];
        Span<double> rawPowerLawPredictions = stackalloc double[LogBlockLength];

        for (int blockStart = 0; blockStart < count; blockStart += LogBlockLength)
        {
            ReadOnlySpan<T> block = span.Slice(blockStart, Math.Min(LogBlockLength, count - blockStart));

            if (plan.MeasureOffsetPowerLaw)
                PredictPowerLaws(blockStart, offsetPowerLawPredictions[..block.Length], rawPowerLawPredictions[..block.Length], offsetPowerLaw, rawPowerLaw, plan.MeasureRawPowerLaw);

            for (int j = 0; j < block.Length; j++)
            {
                int i = blockStart + j;
                CancellationHelper.ThrowIfCancellationRequested(i, token);
                double coordinate = MathHelper.CalculateRange(min, block[j]) / (double)range;
                double indexCoordinate = i / (count - 1.0d);
                rankAccumulator.Update(coordinate, i);
                linearResiduals.Update(coordinate, (linear.Slope * indexCoordinate) + linear.Intercept);

                if (plan.MeasureOffsetExponential)
                    offsetExponentialResiduals.Update(coordinate, offsetExponentialCurve.Predict(indexCoordinate));

                if (plan.MeasureRawExponential)
                    rawExponentialResiduals.Update(coordinate, rawExponentialCurve.Predict(indexCoordinate));

                if (plan.MeasureNormalizedPowerLaw)
                    normalizedPowerLawResiduals.Update(coordinate, plan.IdentityPower ? indexCoordinate : Math.Pow(indexCoordinate, normalizedPowerExponent));

                if (plan.MeasureOffsetPowerLaw)
                {
                    offsetPowerLawResiduals.Update(coordinate, (offsetPowerLawPredictions[j] - 1.0d) / range);
                    if (plan.MeasureRawPowerLaw)
                        rawPowerLawResiduals.Update(coordinate, (rawPowerLawPredictions[j] - rawMinimum) / range);
                }
            }
        }

        CurveResidualStats linearStats = linearResiduals.Complete();
        CurveResidualStats offsetExponentialStats = linearStats;
        if (!plan.ReuseLinearForOffsetExponential)
            offsetExponentialStats = offsetExponentialResiduals.Complete();

        CurveResidualStats offsetPowerLawStats = offsetPowerLawResiduals.Complete();
        CurveResidualStats rawExponentialStats = rawExponentialResiduals.Complete();

        if (plan.ReuseOffsetForRaw)
            rawExponentialStats = offsetExponentialStats;
        else if (plan.ReuseLinearForRawExponential)
            rawExponentialStats = linearStats;

        CurveResidualStats normalizedPowerStats = linearStats;
        if (!plan.ReuseLinearForNormalizedPowerLaw)
            normalizedPowerStats = normalizedPowerLawResiduals.Complete();

        CurveResidualStats rawPowerStats = offsetPowerLawStats;
        if (!plan.ReuseOffsetForRaw)
            rawPowerStats = rawPowerLawResiduals.Complete();

        IntCurveResiduals residuals = new IntCurveResiduals(linearStats,
            offsetExponentialStats,
            rawExponentialStats,
            normalizedPowerStats,
            offsetPowerLawStats,
            rawPowerStats);

        return (rankAccumulator.Complete(), residuals);
    }

    /// <summary>Predicts the unnormalized power-law values exp(intercept + slope * log(i + 1)) for a block of indices.</summary>
    private static void PredictPowerLaws(int startIndex, Span<double> offsetPredictions, Span<double> rawPredictions, IntRegressionEvidence offsetPowerLaw, IntRegressionEvidence rawPowerLaw, bool measureRaw)
    {
        for (int j = 0; j < offsetPredictions.Length; j++)
            offsetPredictions[j] = startIndex + j + 1.0d;

        VectorMathHelper.LogInPlace(offsetPredictions);

        if (measureRaw)
        {
            for (int j = 0; j < rawPredictions.Length; j++)
                rawPredictions[j] = rawPowerLaw.Intercept + (rawPowerLaw.Slope * offsetPredictions[j]);

            VectorMathHelper.ExpInPlace(rawPredictions);
        }

        for (int j = 0; j < offsetPredictions.Length; j++)
            offsetPredictions[j] = offsetPowerLaw.Intercept + (offsetPowerLaw.Slope * offsetPredictions[j]);

        VectorMathHelper.ExpInPlace(offsetPredictions);
    }
}