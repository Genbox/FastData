using System.Runtime.InteropServices;
using Genbox.FastData.Library.Analysis.Analysis.Helpers;

namespace Genbox.FastData.Library.Analysis.Analysis.Accumulators;

/// <summary>Streaming simple linear least-squares regression over (x, y) pairs.</summary>
/// <remarks>
/// Uses Welford-style online updates of the means, centered sums of squares, and centered cross product. The fitted line, the inverse line,
/// and R² all derive from these moments.
/// </remarks>
[StructLayout(LayoutKind.Auto)]
internal struct CenteredRegressionAccumulator
{
    private double _meanX;
    private double _meanY;
    private double _xSumOfSquares;
    private double _ySumOfSquares;
    private double _crossProductSum;

    public int Count { readonly get; private set; }

    public readonly double CalculateRSquared(double minimumSumOfSquares = 0.0d)
    {
        if (_xSumOfSquares <= minimumSumOfSquares || _ySumOfSquares <= minimumSumOfSquares)
            return 0.0d;

        // Divide before multiplying to avoid squared-moment overflow, with scaled correlation as an extreme-ratio fallback.
        double rSquared = (_crossProductSum / _xSumOfSquares) * (_crossProductSum / _ySumOfSquares);

        if (double.IsFinite(rSquared))
            return MathHelper.Clamp01(rSquared);

        double correlation = _crossProductSum / Math.Sqrt(_xSumOfSquares) / Math.Sqrt(_ySumOfSquares);
        return double.IsFinite(correlation) ? MathHelper.Clamp01(correlation * correlation) : 0.0d;
    }

    public readonly double CalculateSlope(double minimumSumOfSquares = 0.0d) => _xSumOfSquares > minimumSumOfSquares ? _crossProductSum / _xSumOfSquares : 0.0d;

    public readonly (double Slope, double Intercept) FitLine(double minimumSumOfSquares = 0.0d)
    {
        double slope = CalculateSlope(minimumSumOfSquares);
        return (slope, _meanY - (slope * _meanX));
    }

    // Reuse the centered moments to fit index as a function of value, rather than invert a value prediction.
    public readonly (double Slope, double Intercept) FitInverseLine(double indexScale)
    {
        double slope = _ySumOfSquares > 0.0d ? (_crossProductSum / _ySumOfSquares) * indexScale : 0.0d;
        return (slope, (_meanX * indexScale) - (slope * _meanY));
    }

    public void Add(double x, double y)
    {
        // Welford's online update accumulates centered variance and covariance without raw-sum cancellation.
        Count++;
        double deltaX = x - _meanX;
        double deltaY = y - _meanY;
        _meanX += deltaX / Count;
        _meanY += deltaY / Count;
        _xSumOfSquares += deltaX * (x - _meanX);
        _ySumOfSquares += deltaY * (y - _meanY);
        _crossProductSum += deltaX * (y - _meanY);
    }
}