using System.Diagnostics.CodeAnalysis;
using Genbox.FastData.Analyzer.UI.Analysis;

namespace Genbox.FastData.Analyzer.UI.Presentation.Charts;

internal sealed record ChartData(
    int TotalValueCount,
    double MinimumValue,
    double MaximumValue,
    IReadOnlyList<ChartPoint> Points,
    decimal ValueOffset,
    decimal ExactMinimumValue,
    decimal ExactMaximumValue,
    Func<double, string>? ValueFormatter = null,
    double MinimumStep = 1.0d)
{
    public double ToChartValue(decimal value) => double.CreateTruncating(value - ValueOffset);

    [SuppressMessage("Major Bug", "S1244:Floating point numbers should not be tested for equality", Justification = "Axis endpoints are the exact chart values of the range limits, which have exact labels.")]
    public string FormatValueAxisLabel(double value)
    {
        if (!double.IsFinite(value))
            return string.Empty;

        if (ValueFormatter != null)
            return ValueFormatter(value);

        if (value.Equals(MinimumValue))
            return FormatExactValue(ExactMinimumValue);

        if (value.Equals(MaximumValue))
            return FormatExactValue(ExactMaximumValue);

        return FormatExactValue(ValueOffset + decimal.CreateTruncating(value));
    }

    private static string FormatExactValue(decimal displayValue) => displayValue.ToInvariant("N0");
}