using System.Diagnostics;
using System.Diagnostics.CodeAnalysis;
using System.Numerics;
using Genbox.FastData.Library.Analysis.Abstracts;
using Genbox.FastData.Library.Analysis.Accumulators;
using Genbox.FastData.Library.Analysis.Enums;
using Genbox.FastData.Library.Analysis.Helpers;
using Genbox.FastData.Library.Analysis.Modeling;
using Genbox.FastData.Library.Analysis.Modeling.Evidence;
using Genbox.FastData.Library.Analysis.Normalization;
using Genbox.FastData.Library.Analysis.Reports;
using Genbox.FastData.Library.Analysis.Stats;

namespace Genbox.FastData.Library.Analysis;

/// <summary>Analyzes prepared finite <see langword="float" /> and <see langword="double" /> key sets.</summary>
/// <remarks>
/// Prepared input is globally sorted ascending and duplicate-free. The complete input and every analyzed segment contain at least two values.
/// <para>
/// Analysis streams the accumulators over normalized coordinates in one pass, measures curve residuals in a second, and makes a third pass
/// for gap entropy, which needs the final mean gap. When a power law is selected, a sampled weighted log-log fit may refine its exponent at
/// the cost of one more residual pass.
/// </para>
/// </remarks>
public sealed class FloatAnalyzer<T> : IDataAnalyzer<T, FloatSegmentReport<T>> where T : struct, IFloatingPointIeee754<T>
{
    /// <inheritdoc />
    public FloatSegmentReport<T> AnalyzeSegment(ReadOnlyMemory<T> values, int segmentIndex, int startIndex, int length, CancellationToken token)
    {
        ReadOnlySpan<T> allSpan = values.Span;
        FloatAnalysisReport<T> report = Analyze(values.Slice(startIndex, length), token);
        double? gap = null;

        if (startIndex > 0)
        {
            FloatNormalizationContext normalizer = FloatNormalizationContext.Create(allSpan[0], allSpan[^1]);
            double previous = double.CreateChecked(allSpan[startIndex - 1]);
            double current = double.CreateChecked(allSpan[startIndex]);
            gap = normalizer.NormalizedDistance(previous, current);
        }

        int endIndex = startIndex + length;
        return new FloatSegmentReport<T>(segmentIndex, startIndex, endIndex, gap, report);
    }

    [SuppressMessage("Design", "CA1000:Do not declare static members on generic types", Justification = "The whole-set analysis shares the type parameter of the segment analyzer, and callers pass it as a method group.")]
    public static FloatAnalysisReport<T> Analyze(ReadOnlyMemory<T> values, CancellationToken token = default)
    {
        ReadOnlySpan<T> span = values.Span;
        Debug.Assert(span.Length >= 2, "Analysis requires at least two sorted, unique values.");

        int count = span.Length;
        T min = span[0];
        T max = span[^1];
        FloatNormalizationContext normalizer = FloatNormalizationContext.Create(min, max);
        int distributionBucketCount = Math.Min(AnalysisConstants.DefaultDistributionBucketCount, count);
        EqualRangeBucketAccumulator bucketAccumulator = new EqualRangeBucketAccumulator(distributionBucketCount);
        FloatGapStatsAccumulator gapAccumulator = new FloatGapStatsAccumulator();
        FloatCurveAccumulator curveAccumulator = new FloatCurveAccumulator(count);
        Span<Int128> meanBins = stackalloc Int128[FloatMeanAccumulator.BinCount];
        FloatMeanAccumulator meanAccumulator = new FloatMeanAccumulator(meanBins);
        double previousValue = 0.0d;
        double maximumQuantileDeviation = 0.0d;
        Span<double> coordinates = stackalloc double[FloatCurveAccumulator.BlockLength];
        Span<double> normalizedGaps = stackalloc double[FloatCurveAccumulator.BlockLength];

        for (int blockStart = 0; blockStart < count; blockStart += FloatCurveAccumulator.BlockLength)
        {
            int blockLength = Math.Min(FloatCurveAccumulator.BlockLength, count - blockStart);

            for (int j = 0; j < blockLength; j++)
            {
                int i = blockStart + j;
                CancellationHelper.ThrowIfCancellationRequested(i, token);

                double value = double.CreateChecked(span[i]);
                meanAccumulator.Update(value);
                double coordinate = normalizer.Normalize(value);
                maximumQuantileDeviation = Math.Max(maximumQuantileDeviation, Math.Abs(coordinate - (i / (count - 1.0d))));
                double normalizedGap = i == 0 ? 0.0d : normalizer.NormalizedDistance(previousValue, value);

                if (i > 0)
                    gapAccumulator.Update(normalizedGap);

                bucketAccumulator.UpdateNormalized(coordinate);
                coordinates[j] = coordinate;
                normalizedGaps[j] = normalizedGap;
                previousValue = value;
            }

            curveAccumulator.UpdateBlock(blockStart, coordinates[..blockLength], normalizedGaps[..blockLength]);
        }

        double leftMidpoint = normalizer.Normalize(double.CreateChecked(span[(count - 1) / 2]));
        double rightMidpoint = normalizer.Normalize(double.CreateChecked(span[count / 2]));
        double midpoint = (leftMidpoint + rightMidpoint) * 0.5d;
        FloatCurveEvidence curveEvidence = curveAccumulator.Snapshot(midpoint);
        (double valueSlope, double valueIntercept) = curveAccumulator.FitValuePrediction();
        (double rankSlope, double rankIntercept) = curveAccumulator.FitRankPrediction();
        (LinearRankModel rankPrediction, FloatCurveResiduals residuals) = MeasureResiduals(span, in normalizer, in curveEvidence, valueSlope, valueIntercept, rankSlope, rankIntercept, token);

        FloatGapStats gaps = gapAccumulator.Complete(span, in normalizer, token);
        EqualRangeBucketStats bucketStats = bucketAccumulator.Snapshot();
        FloatBucketStats buckets = new FloatBucketStats(bucketStats.Entropy, bucketStats.NormalizedEntropy, maximumQuantileDeviation, bucketAccumulator.CalculateOccupancyDispersion());
        FloatModelFits fits = FloatModelScorer.Score(in curveEvidence, in residuals, in gaps, buckets);

        // Refine only an already-selected power law; retain scores unless its fit changes.
        if (residuals.PowerLaw.RootMeanSquareError > AnalysisConstants.NumericalTolerance &&
            fits.SelectedModel.Type == ModelType.PowerLaw &&
            TryRefinePowerLaw(span, in normalizer, ref curveEvidence, ref residuals, fits.PowerLaw.Score, token))
            fits = FloatModelScorer.Score(in curveEvidence, in residuals, in gaps, buckets);

        ModelFitSet models = fits.ToModelFitSet();
        int middle = count / 2;
        double median;

        if ((count & 1) == 1)
            median = double.CreateChecked(span[middle]);
        else
        {
            double left = double.CreateChecked(span[middle - 1]);
            double right = double.CreateChecked(span[middle]);
            double sum = left + right;
            median = double.IsFinite(sum) ? sum * 0.5d : (left * 0.5d) + (right * 0.5d);
        }

        double mean = meanAccumulator.Complete(count);
        FloatValueStats<T> valueStats = new FloatValueStats<T>(min, max, mean, median, count);
        return new FloatAnalysisReport<T>(valueStats, gaps, buckets, models, rankPrediction, residuals.Exponential, residuals.PowerLaw, residuals.Linear);
    }

    /// <summary>Measures the rank predictor and the linear, exponential, and power-law residuals in one pass.</summary>
    private static (LinearRankModel RankPrediction, FloatCurveResiduals Residuals) MeasureResiduals(ReadOnlySpan<T> span, in FloatNormalizationContext normalizer, in FloatCurveEvidence evidence, double valueSlope, double valueIntercept, double rankSlope, double rankIntercept, CancellationToken token)
    {
        int count = span.Length;
        bool measureExponential = evidence.ExponentialSampleCount >= 3;
        bool measurePowerLaw = evidence.PowerLawSampleCount >= 3;
        ExponentialCurve exponentialCurve = new ExponentialCurve(evidence.ExponentialSlope);
        PowerCurve powerCurve = new PowerCurve(count, evidence.PowerLawExponent);
        RankPredictionAccumulator rankAccumulator = new RankPredictionAccumulator(count, rankSlope, rankIntercept);
        CurveResidualAccumulator linearResiduals = new CurveResidualAccumulator();
        CurveResidualAccumulator exponentialResiduals = new CurveResidualAccumulator();
        CurveResidualAccumulator powerLawResiduals = new CurveResidualAccumulator();

        for (int i = 0; i < count; i++)
        {
            CancellationHelper.ThrowIfCancellationRequested(i, token);
            double coordinate = normalizer.Normalize(double.CreateChecked(span[i]));
            double indexCoordinate = i / (count - 1.0d);
            rankAccumulator.Update(coordinate, i);
            linearResiduals.Update(coordinate, (valueSlope * indexCoordinate) + valueIntercept);

            if (measureExponential)
                exponentialResiduals.Update(coordinate, exponentialCurve.Predict(indexCoordinate));

            if (measurePowerLaw)
                powerLawResiduals.Update(coordinate, powerCurve.Predict(i));
        }

        LinearRankModel rank = rankAccumulator.Complete();
        CurveResidualStats linear = linearResiduals.Complete();
        CurveResidualStats exponential = exponentialResiduals.Complete();
        CurveResidualStats powerLaw = powerLawResiduals.Complete();
        FloatCurveResiduals residuals = new FloatCurveResiduals(linear, exponential, powerLaw);
        return (rank, residuals);
    }

    private static bool TryRefinePowerLaw(ReadOnlySpan<T> values, in FloatNormalizationContext normalizer, ref FloatCurveEvidence evidence, ref FloatCurveResiduals curveResiduals, double currentScore, CancellationToken token)
    {
        CurveResidualStats residuals = curveResiduals.PowerLaw;
        double exponent = CurveFitHelper.FitValueWeightedPowerExponent(values, in normalizer, evidence.PowerLawExponent);

        // Sub-part-per-million parameter changes do not justify another complete scan.
        if (exponent <= 0.0d || Math.Abs(exponent - evidence.PowerLawExponent) <= 1e-6d * Math.Max(1.0d, Math.Abs(evidence.PowerLawExponent)))
            return false;

        PowerCurve curve = new PowerCurve(values.Length, exponent);
        CurveResidualStats refinedResiduals = curve.MeasureResiduals(values, in normalizer, token);

        if (refinedResiduals.RootMeanSquareError < residuals.RootMeanSquareError &&
            CurveFitHelper.ResidualQuality(refinedResiduals) >= CurveFitHelper.ResidualQuality(residuals) &&
            FloatModelScorer.CalculatePowerLawScore(exponent, refinedResiduals) >= currentScore)
        {
            evidence = evidence with { PowerLawExponent = exponent };
            curveResiduals = curveResiduals with { PowerLaw = refinedResiduals };
            return true;
        }

        return false;
    }
}