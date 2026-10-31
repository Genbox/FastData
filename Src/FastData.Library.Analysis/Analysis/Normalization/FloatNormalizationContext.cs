using System.Numerics;
using System.Runtime.InteropServices;
using Genbox.FastData.Library.Analysis.Analysis.Helpers;

namespace Genbox.FastData.Library.Analysis.Analysis.Normalization;

[StructLayout(LayoutKind.Auto)]
internal readonly struct FloatNormalizationContext
{
    private readonly double _min;
    private readonly double _max;
    private readonly double _range;
    private readonly double _scale;
    private readonly double _scaledRange;

    public FloatNormalizationContext(double min, double max)
    {
        _min = min;
        _max = max;
        _range = max - min;

        if (double.IsFinite(_range))
        {
            _scale = 0.0d;
            _scaledRange = 0.0d;
            return;
        }

        _scale = Math.Max(Math.Abs(min), Math.Abs(max));
        _scaledRange = (max / _scale) - (min / _scale);
    }

    public static FloatNormalizationContext Create<T>(T min, T max) where T : IFloatingPointIeee754<T> => new FloatNormalizationContext(double.CreateChecked(min), double.CreateChecked(max));

    public double Normalize(double value) => NormalizedDistance(_min, value);

    /// <summary>Maps a normalized coordinate back to a value between the endpoints.</summary>
    public double Denormalize(double coordinate)
    {
        if (coordinate <= 0.0d)
            return _min;

        if (coordinate >= 1.0d)
            return _max;

        if (double.IsFinite(_range))
            return _min + (_range * coordinate);

        return ((_min / _scale) + (_scaledRange * coordinate)) * _scale;
    }

    public double NormalizedDistance(double from, double to)
    {
        // Callers provide finite values satisfying min <= from <= to <= max and min < max.

        // A normalized quotient can underflow to zero in either path; downstream transformed fits track coverage.
        // Divide directly when safe, otherwise scale first to avoid overflowing the endpoint range. Clamp only to
        // absorb floating-point rounding at 0 and 1, not to support out-of-range or reversed inputs.
        if (double.IsFinite(_range))
            return MathHelper.Clamp01((to - from) / _range);

        // Nearby endpoints can round to the same scaled value even when their normalized gap is representable.
        double difference = to - from;
        double distance = double.IsFinite(difference) ? difference / _scale / _scaledRange : ((to / _scale) - (from / _scale)) / _scaledRange;
        return MathHelper.Clamp01(distance);
    }
}