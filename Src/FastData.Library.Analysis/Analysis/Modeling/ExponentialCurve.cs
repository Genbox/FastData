using System.Runtime.InteropServices;

namespace Genbox.FastData.Library.Analysis.Analysis.Modeling;

/// <summary>Endpoint-anchored normalized values for a shifted exponential, with its denominator computed once.</summary>
[StructLayout(LayoutKind.Auto)]
internal readonly struct ExponentialCurve(double slope)
{
    // ExpM1 avoids cancellation around zero. Scaling is needed only when the positive exponent could overflow.
    private readonly bool _scaled = slope > 700.0d;
    private readonly double _denominator = double.ExpM1(slope > 700.0d ? -slope : slope);

    public double Predict(double coordinate)
    {
        if (slope == 0.0d)
            return coordinate;

        if (_scaled)
            return (Math.Exp(slope * (coordinate - 1.0d)) * double.ExpM1(-slope * coordinate)) / _denominator;

        return double.ExpM1(slope * coordinate) / _denominator;
    }
}