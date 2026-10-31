using System.Runtime.InteropServices;
using Genbox.FastData.Library.Analysis.Analysis.Stats;

namespace Genbox.FastData.Library.Analysis.Analysis.Accumulators;

/// <summary>Streams residual statistics in constant memory.</summary>
/// <remarks>
/// Keeps a sum of squared residuals for the RMS error, the running maximum absolute residual, and a signed prefix sum whose largest magnitude
/// measures sustained drift.
/// </remarks>
[StructLayout(LayoutKind.Auto)]
internal struct CurveResidualAccumulator
{
    private int _count;
    private double _squaredErrorSum;
    private double _maxError;
    private double _residualSum;
    private double _maxDrift;

    public void Update(double observed, double predicted)
    {
        double residual = observed - predicted;
        _count++;
        _squaredErrorSum += residual * residual;
        _maxError = Math.Max(_maxError, Math.Abs(residual));
        _residualSum += residual;
        _maxDrift = Math.Max(_maxDrift, Math.Abs(_residualSum));
    }

    public readonly CurveResidualStats Complete()
    {
        if (_count == 0)
            return default;

        double rmsError = Math.Sqrt(_squaredErrorSum / _count);
        double cumulativeError = _maxDrift / _count;
        return new CurveResidualStats(_count, rmsError, _maxError, cumulativeError);
    }
}