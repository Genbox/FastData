using System.Numerics;
using System.Runtime.InteropServices;
using System.Runtime.Intrinsics;
using Genbox.FastData.Library.Analysis.Analysis.Accumulators;
using Genbox.FastData.Library.Analysis.Analysis.Helpers;
using Genbox.FastData.Library.Analysis.Analysis.Normalization;
using Genbox.FastData.Library.Analysis.Analysis.Stats;

namespace Genbox.FastData.Library.Analysis.Analysis.Modeling;

/// <summary>Normalized-rank power predictions, sharing cached vector blocks and a scalar fallback.</summary>
[StructLayout(LayoutKind.Auto)]
internal struct PowerCurve(int count, double exponent)
{
    private readonly double _lastIndex = count - 1.0d;
    private readonly double _exponent = exponent;
    private readonly bool _vectorized = Vector256.IsHardwareAccelerated && exponent > 0.0d && Math.Abs(exponent - 1.0d) > AnalysisConstants.NumericalTolerance;

    // The partial final block uses scalar predictions, so every caller gets the same value for an index.
    private readonly int _vectorEnd = count - (count % Vector256<double>.Count);
    private int _blockStart = -1;
    private Vector256<double> _predictions;

    public double Predict(int index)
    {
        if (!_vectorized || index >= _vectorEnd)
            return PredictScalar(index);

        int lane = index & (Vector256<double>.Count - 1);
        int blockStart = index - lane;

        if (blockStart != _blockStart)
        {
            Vector256<double> offsets = Vector256.Create(0.0d, 1.0d, 2.0d, 3.0d);
            Vector256<double> coordinates = (Vector256.Create((double)blockStart) + offsets) / Vector256.Create(_lastIndex);
            _predictions = Vector256.Exp(Vector256.Log(coordinates) * Vector256.Create(_exponent));
            _blockStart = blockStart;
        }

        return _predictions.GetElement(lane);
    }

    public CurveResidualStats MeasureResiduals<T>(ReadOnlySpan<T> values, in FloatNormalizationContext normalizer, CancellationToken token) where T : struct, IFloatingPointIeee754<T>
    {
        CurveResidualAccumulator accumulator = new CurveResidualAccumulator();

        for (int i = 0; i < values.Length; i++)
        {
            CancellationHelper.ThrowIfCancellationRequested(i, token);
            accumulator.Update(normalizer.Normalize(double.CreateChecked(values[i])), Predict(i));
        }

        return accumulator.Complete();
    }

    private readonly double PredictScalar(int index) => Math.Pow(index / _lastIndex, _exponent);
}