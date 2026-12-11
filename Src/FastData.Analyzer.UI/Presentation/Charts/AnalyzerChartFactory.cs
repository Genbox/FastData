using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Numerics;
using Genbox.FastData.Library.Analysis.Enums;
using Genbox.FastData.Library.Analysis.Helpers;
using Genbox.FastData.Library.Analysis.Normalization;
using Genbox.FastData.Library.Analysis.Reports;
using Genbox.FastData.Library.Analysis.Stats;
using Genbox.FastData.Analyzer.UI.Analysis;
using Genbox.FastData.Analyzer.UI.Features.Bits;
using Genbox.FastData.Analyzer.UI.Features.Distribution;
using LiveChartsCore;
using LiveChartsCore.Defaults;
using LiveChartsCore.Measure;
using LiveChartsCore.SkiaSharpView;
using LiveChartsCore.SkiaSharpView.Painting;
using LiveChartsCore.SkiaSharpView.Painting.Effects;
using SkiaSharp;

namespace Genbox.FastData.Analyzer.UI.Presentation.Charts;

internal static class AnalyzerChartFactory
{
    private const int MaxChartPointCount = 4096;
    private const double MaxExactlyRepresentedInteger = 9007199254740992.0d;

    public static ChartDefinition CreateValueLine(ChartData chart, string name, AnalyzerChartPalette palette, string valueLabel) =>
        new ChartDefinition(CreateValueLineSeries(chart, name, palette, valueLabel), CreateIndexAxes(chart, palette), CreateValueAxes(chart, palette));

    public static ChartDefinition CreateSegments(ChartData chart, IReadOnlyList<IntMergedSegmentReport> segments, IReadOnlyList<IntegerSegmentStateItem> source, AnalyzerChartPalette palette) =>
        new ChartDefinition(CreateSegmentSeries(chart, segments, source, palette), CreateIndexAxes(chart, palette), CreateValueAxes(chart, palette));

    public static ChartDefinition CreateFloatingPointSegments(ChartData chart, IReadOnlyList<FloatingPointSegmentStateItem> segments, AnalyzerChartPalette palette) =>
        new ChartDefinition(CreateFloatingPointSegmentSeries(chart, segments), CreateIndexAxes(chart, palette), CreateValueAxes(chart, palette));

    public static ChartDefinition CreateDistribution(IReadOnlyList<ValueDistributionBucketViewModel> buckets, bool percent, bool log, AnalyzerChartPalette palette) =>
        new ChartDefinition(CreateDistributionSeries(buckets, percent, log, palette), CreateDistributionXAxes(buckets, palette), CreateDistributionYAxes(buckets, percent, log, palette));

    public static ChartDefinition CreateBitDistribution(IReadOnlyList<BitDistributionBucketViewModel> buckets, AnalyzerChartPalette palette) =>
        CreateBits(CreateBitDistributionSeries(buckets, palette), buckets, palette);

    public static ChartDefinition CreateBitEntropy(IReadOnlyList<BitDistributionBucketViewModel> buckets, AnalyzerChartPalette palette) =>
        CreateBits(CreateBitEntropySeries(buckets, palette), buckets, palette);

    public static ChartDefinition CreateDeltaBitDistribution(IReadOnlyList<BitDistributionBucketViewModel> buckets, AnalyzerChartPalette palette) =>
        CreateBits(CreateDeltaBitDistributionSeries(buckets, palette), buckets, palette);

    private static ChartDefinition CreateBits(ISeries[] series, IReadOnlyList<BitDistributionBucketViewModel> buckets, AnalyzerChartPalette palette) =>
        new ChartDefinition(series, CreateBitDistributionXAxes(buckets, palette), CreatePercentAxes(palette), CreateBitGroupSections(buckets.Count, palette));

    public static ChartDefinition CreatePopcount(IReadOnlyList<PopcountBucketViewModel> buckets, AnalyzerChartPalette palette) =>
        new ChartDefinition(CreatePopcountSeries(buckets, palette), CreatePopcountXAxes(buckets, palette), CreatePopcountYAxes(buckets, palette));

    public static ChartDefinition CreateTradeoff((string Name, double Bytes, double Nanoseconds, bool IsPareto)[] points, bool logTime, AnalyzerChartPalette palette)
    {
        (string Name, double Bytes, double Nanoseconds, bool IsPareto)[] focus = points.Where(static point => point.IsPareto).ToArray();
        return new ChartDefinition(CreateTradeoffSeries(points, logTime, palette), CreateTradeoffXAxes(logTime || focus.Length == 0 ? points : focus, palette), CreateTradeoffYAxes(points, logTime, palette));
    }

    public static string FormatModelType(ModelType type) => type switch
    {
        ModelType.PiecewiseLinear => "Piecewise linear",
        ModelType.PowerLaw => "Power law",
        ModelType.UniformRandom => "Uniform random",
        ModelType.BitPattern => "Bit pattern",
        ModelType.DenseRanges => "Dense ranges",
        ModelType.PeriodicGaps => "Periodic gaps",
        _ => type.ToString()
    };

    public static string GetModelBackground(ModelType type)
    {
        SKColor color = GetModelColor(type, 84);
        return $"#{color.Alpha:X2}{color.Red:X2}{color.Green:X2}{color.Blue:X2}";
    }

    public static ChartData CreateBaseChart<T>(T[] values) where T : struct, IBinaryInteger<T>
    {
        int valueCount = values.Length;
        T minimumValue = values[0];
        T maximumValue = values[valueCount - 1];
        decimal exactMin = decimal.CreateTruncating(minimumValue);
        decimal exactMax = decimal.CreateTruncating(maximumValue);
        double directMinimum = double.CreateTruncating(minimumValue);
        double directMaximum = double.CreateTruncating(maximumValue);
        bool useOffset = ShouldUseOffsetChart(directMinimum, directMaximum);
        decimal valueOffset = useOffset ? exactMin : decimal.Zero;
        double minimum = useOffset ? 0.0d : directMinimum;
        double maximum = directMaximum;

        if (useOffset)
        {
            ulong range = MathHelper.CalculateRange(minimumValue, maximumValue);
            maximum = double.CreateTruncating(range);
        }

        ChartPoint[] points = CreateSampledPoints(valueCount, index => new ChartPoint(index,
            double.CreateTruncating(decimal.CreateTruncating(values[index]) - valueOffset), values[index].ToInvariant("N0")));

        return new ChartData(valueCount, minimum, maximum, points, valueOffset, exactMin, exactMax);
    }

    public static ChartData CreateStringLengthChart(StringLengthStats lengths)
    {
        if (lengths.Count <= 0 || lengths.Frequencies.IsEmpty)
            throw new ArgumentException("At least one string length is required.", nameof(lengths));

        // Sampled indexes increase, so one pass over the length frequencies finds each sorted position's length.
        ReadOnlyMemory<StringLengthFrequency> frequencies = lengths.Frequencies;
        int frequencyIndex = 0;
        int cumulativeCount = frequencies.Span[0].Count;
        ChartPoint[] points = CreateSampledPoints(lengths.Count, valueIndex =>
        {
            while (valueIndex >= cumulativeCount)
                cumulativeCount += frequencies.Span[++frequencyIndex].Count;

            return new ChartPoint(valueIndex, frequencies.Span[frequencyIndex].Length);
        });

        double minimum = lengths.Min;
        double maximum = lengths.Max;
        decimal exactMin = decimal.CreateChecked(lengths.Min);
        decimal exactMax = decimal.CreateChecked(lengths.Max);

        if (Math.Abs(maximum - minimum) <= double.Epsilon)
        {
            minimum -= 1.0d;
            maximum += 1.0d;
            exactMin -= 1m;
            exactMax += 1m;
        }

        return new ChartData(lengths.Count,
            minimum,
            maximum,
            points,
            decimal.Zero,
            exactMin,
            exactMax);
    }

    public static ChartData CreateFloatingPointChart<T>(T[] values) where T : struct, IFloatingPointIeee754<T>, IFormattable
    {
        int valueCount = values.Length;
        double sourceMin = double.CreateChecked(values[0]);
        double sourceMax = double.CreateChecked(values[valueCount - 1]);
        bool useScale = !double.IsFinite(sourceMax - sourceMin);
        FloatNormalizationContext normalizer = new FloatNormalizationContext(sourceMin, sourceMax);
        double minimum = useScale ? 0.0d : sourceMin;
        double maximum = useScale ? 1.0d : sourceMax;
        string displayFormat = AnalyzerNumberFormat.GetFloatingPointDisplayFormat(values[0], values[valueCount - 1]);
        ChartPoint[] points = CreateSampledPoints(valueCount, index =>
        {
            double value = double.CreateChecked(values[index]);
            return new ChartPoint(index, useScale ? normalizer.Normalize(value) : value, AnalyzerNumberFormat.FormatFloatingPointExact(values[index]));
        });

        return new ChartData(valueCount,
            minimum,
            maximum,
            points,
            decimal.Zero,
            decimal.Zero,
            decimal.Zero,
            value =>
            {
                double originalValue = useScale ? normalizer.Denormalize(value) : value;
                return T.CreateChecked(originalValue).ToString(displayFormat, CultureInfo.InvariantCulture);
            },
            0.0d);
    }

    public static ISeries[] CreateValueLineSeries(ChartData chart, string name, AnalyzerChartPalette palette, string valueLabel = "Value") =>
    [
        CreateLine(name, CreateOverviewPoints(chart, name, valueLabel), palette.ValueColor, 2.0f)
    ];

    public static ISeries[] CreateSegmentSeries(ChartData chart, IReadOnlyList<IntMergedSegmentReport> segments, IReadOnlyList<IntegerSegmentStateItem> sourceSegments, AnalyzerChartPalette palette)
    {
        List<ISeries> series = new List<ISeries>(CreateModelLineSeries(chart, segments.Select(static segment => (segment.StartIndex, segment.EndIndex, segment.ModelType, segment.AverageRecognitionScore))));
        ScatterSeries<ObservablePoint>? boundarySeries = CreateSegmentBoundarySeries(chart, segments, sourceSegments, palette);

        if (boundarySeries != null)
            series.Add(boundarySeries);

        return series.ToArray();
    }

    public static ISeries[] CreateFloatingPointSegmentSeries(ChartData chart, IReadOnlyList<FloatingPointSegmentStateItem> segments) =>
        CreateModelLineSeries(chart, segments.Select(static segment => (segment.StartIndex, segment.EndIndex, segment.ModelType, segment.Confidence)));

    /// <summary>One line per region, colored by its model. Each region shares its first point with the previous one so the line stays continuous.</summary>
    private static ISeries[] CreateModelLineSeries(ChartData chart, IEnumerable<(int StartIndex, int EndIndex, ModelType ModelType, double Confidence)> segments)
    {
        List<ISeries> series = new List<ISeries>();
        IReadOnlyList<ChartPoint> points = chart.Points;
        int next = 0;
        int regionIndex = 0;
        ChartToolTipPoint? lastPoint = null;

        foreach ((int startIndex, int endIndex, ModelType modelType, double confidence) in segments)
        {
            List<ObservablePoint> values = new List<ObservablePoint>();
            if (lastPoint != null)
                values.Add(new ChartToolTipPoint(lastPoint.X!.Value, lastPoint.Y!.Value, lastPoint.ToolTipTitle, lastPoint.ToolTipRows));

            int connecting = values.Count;

            while (next < points.Count && points[next].Index < endIndex)
            {
                if (points[next].Index >= startIndex)
                {
                    ChartPoint point = points[next];
                    lastPoint = CreateSegmentPoint(chart, point.Index, point.Value, regionIndex, modelType, confidence, point.ExactValue);
                    values.Add(lastPoint);
                }

                next++;
            }

            regionIndex++;

            // A region narrower than the sampling stride has no point of its own.
            if (values.Count == connecting)
                continue;

            series.Add(CreateLine(FormatModelType(modelType), values.ToArray(), GetModelColor(modelType, 255), 2.5f));
        }

        return series.ToArray();
    }

    private static LineSeries<ObservablePoint> CreateLine(string name, ObservablePoint[] values, SKColor color, float thickness) => new LineSeries<ObservablePoint>
    {
        Name = name,
        Values = values,
        Fill = null,
        GeometrySize = 0.0d,
        GeometryFill = null,
        GeometryStroke = null,
        LineSmoothness = 0.0d,
        Stroke = new SolidColorPaint(color, thickness)
    };

    private static ChartToolTipPoint CreateSegmentPoint(ChartData chart, double index, double value, int regionIndex, ModelType modelType, double confidence, string? exactValue = null) =>
        new ChartToolTipPoint(index, value, $"Segment S{regionIndex.ToString(CultureInfo.InvariantCulture)} · {FormatModelType(modelType)}",
        [
            new ChartToolTipRow("Index", index.ToInvariant("N0")),
            new ChartToolTipRow("Value", exactValue ?? chart.FormatValueAxisLabel(value)),
            new ChartToolTipRow("Confidence", confidence.ToInvariant("P1"))
        ]);

    public static Axis[] CreateIndexAxes(ChartData chart, AnalyzerChartPalette palette) =>
        [CreateValueAxis(null, 0.0d, Math.Max(0.0d, chart.TotalValueCount - 1.0d), 1.0d, FormatIntegerAxisLabel, palette)];

    public static Axis[] CreateValueAxes(ChartData chart, AnalyzerChartPalette palette) =>
        [CreateValueAxis(null, chart.MinimumValue, chart.MaximumValue, chart.MinimumStep, chart.FormatValueAxisLabel, palette)];

    public static ISeries[] CreateDistributionSeries(IReadOnlyList<ValueDistributionBucketViewModel> buckets, bool usePercent, bool useLogScale, AnalyzerChartPalette palette)
    {
        (double maxValue, double logMinimumLimit, _) = CalculateDistributionAxisRange(buckets, usePercent);
        ObservablePoint[] values = new ObservablePoint[buckets.Count];
        ObservablePoint[] cdfValues = new ObservablePoint[buckets.Count];
        double cumulativeShare = 0.0d;

        for (int i = 0; i < buckets.Count; i++)
        {
            ValueDistributionBucketViewModel bucket = buckets[i];
            double value = GetDistributionDisplayValue(bucket, usePercent);
            double displayed = value;
            if (useLogScale)
                displayed = value > 0.0d ? Math.Log10(value) : double.NaN;
            cumulativeShare = Math.Min(1.0d, cumulativeShare + bucket.Share);
            values[i] = new ChartToolTipPoint(i, displayed, $"Bucket {bucket.Bucket}",
            [
                new ChartToolTipRow("Range", bucket.EffectiveRangeToolTip),
                new ChartToolTipRow("Count", bucket.Count),
                new ChartToolTipRow("Share", bucket.Percent),
                new ChartToolTipRow("Cumulative share", cumulativeShare.ToInvariant("P1"))
            ]);
            cdfValues[i] = new ObservablePoint(i, cumulativeShare);
        }

        ColumnSeries<ObservablePoint> columns = new ColumnSeries<ObservablePoint>
        {
            Name = string.Empty,
            Values = values,
            Pivot = useLogScale && maxValue > 0.0d ? logMinimumLimit : 0.0d,
            Fill = new SolidColorPaint(palette.ValueColor),
            Stroke = null,
            MiniatureShapeSize = 0.0d,
            MiniatureStrokeThickness = 0.0d,
            MaxBarWidth = 44.0d,
            Padding = 3.0d,
            Rx = 5.0d,
            Ry = 5.0d,
            ShowDataLabels = false
        };

        return
        [
            columns,
            new LineSeries<ObservablePoint>
            {
                Name = "Cumulative distribution",
                Values = cdfValues,
                Fill = null,
                GeometrySize = 4.0d,
                LineSmoothness = 0.0d,
                Stroke = new SolidColorPaint(palette.CdfColor, 2.0f),
                ScalesYAt = 1,
                IsHoverable = false,
                MiniatureShapeSize = 0.0d,
                MiniatureStrokeThickness = 0.0d
            }
        ];
    }

    public static Axis[] CreateDistributionXAxes(IReadOnlyList<ValueDistributionBucketViewModel> buckets, AnalyzerChartPalette palette)
    {
        string[] labels = new string[buckets.Count];

        for (int i = 0; i < buckets.Count; i++)
            labels[i] = buckets[i].AxisLabel ?? buckets[i].Range;

        return CreateCategoryAxes("Value / range", labels, palette, Math.Max(1.0d, Math.Ceiling(buckets.Count / 8.0d)));
    }

    public static Axis[] CreateDistributionYAxes(IReadOnlyList<ValueDistributionBucketViewModel> buckets, bool usePercent, bool useLogScale, AnalyzerChartPalette palette)
    {
        (double maxValue, double logMinimumLimit, double logMaximumLimit) = CalculateDistributionAxisRange(buckets, usePercent);

        bool logarithmic = useLogScale && maxValue > 0.0d;
        double linearMaximum = usePercent ? 1.0d : Math.Max(1.0d, maxValue * 1.14d);
        Axis valueAxis = CreateValueAxis(usePercent ? "Percent" : "Count", logarithmic ? logMinimumLimit : 0.0d, logarithmic ? logMaximumLimit : linearMaximum,
            !logarithmic && usePercent ? 0.25d : 1.0d, value => FormatDistributionAxisLabel(logarithmic ? Math.Pow(10.0d, value) : value, usePercent), palette);

        return
        [
            valueAxis,
            new Axis
            {
                Name = "Cumulative distribution",
                Position = AxisPosition.End,
                MinLimit = 0.0d,
                MaxLimit = 1.0d,
                MinStep = 0.25d,
                NamePaint = new SolidColorPaint(palette.CdfColor),
                NameTextSize = 12.0d,
                LabelsPaint = new SolidColorPaint(palette.CdfColor),
                SeparatorsPaint = null,
                TextSize = 12.0d,
                Labeler = value => value.ToInvariant("P0")
            }
        ];
    }

    public static ISeries[] CreateBitDistributionSeries(IReadOnlyList<BitDistributionBucketViewModel> buckets, AnalyzerChartPalette palette) => CreateBucketSeries(buckets, "Set ratio", palette.ValueColor, static bucket => bucket.Ratio, static bucket => $"Bit {bucket.Bit}", static bucket => CreateBitToolTipRows(bucket));

    public static ISeries[] CreateBitEntropySeries(IReadOnlyList<BitDistributionBucketViewModel> buckets, AnalyzerChartPalette palette) => CreateBucketSeries(buckets, "Entropy", palette.EntropyColor, static bucket => bucket.Entropy, static bucket => $"Bit {bucket.Bit}", static bucket => CreateBitToolTipRows(bucket));

    public static ISeries[] CreateDeltaBitDistributionSeries(IReadOnlyList<BitDistributionBucketViewModel> buckets, AnalyzerChartPalette palette) => CreateBucketSeries(buckets, "Gap bit set ratio", palette.DeltaColor, static bucket => bucket.Ratio, static bucket => $"Delta bit {bucket.Bit}", static bucket => CreateBitToolTipRows(bucket, "gaps"));

    public static ISeries[] CreatePopcountSeries(IReadOnlyList<PopcountBucketViewModel> buckets, AnalyzerChartPalette palette) => CreateBucketSeries(buckets, "Count", palette.PopcountColor, static bucket => bucket.CountValue, static bucket => $"Popcount {bucket.Popcount}", static bucket =>
    [
        new ChartToolTipRow("Count", bucket.Count),
        new ChartToolTipRow("Share", bucket.Percent),
        new ChartToolTipRow("Total values", bucket.TotalValueCount.ToInvariant("N0"))
    ], 28.0d);

    private static ISeries[] CreateBucketSeries<T>(IReadOnlyList<T> buckets, string name, SKColor color,
                                                   Func<T, double> getValue, Func<T, string> formatLabel, Func<T, IReadOnlyList<ChartToolTipRow>> createRows, double maxBarWidth = 20.0d)
    {
        ObservablePoint[] values = new ObservablePoint[buckets.Count];
        for (int i = 0; i < buckets.Count; i++)
            values[i] = new ChartToolTipPoint(i, getValue(buckets[i]), formatLabel(buckets[i]), createRows(buckets[i]));

        return
        [
            new ColumnSeries<ObservablePoint>
            {
                Name = name,
                Values = values,
                Fill = new SolidColorPaint(color),
                Stroke = null,
                MaxBarWidth = maxBarWidth,
                Padding = 3.0d,
                Rx = 3.0d,
                Ry = 3.0d,
                ShowDataLabels = false
            }
        ];
    }

    // The small Bits charts omit axis titles: the panel title and subtitle name both axes, and the titles cost a third of the plot.
    public static Axis[] CreateBitDistributionXAxes(IReadOnlyList<BitDistributionBucketViewModel> buckets, AnalyzerChartPalette palette) => CreateCategoryAxes(null, buckets.Select(static bucket => bucket.Bit.ToInvariant("D")).ToArray(), palette);

    public static Axis[] CreatePopcountXAxes(IReadOnlyList<PopcountBucketViewModel> buckets, AnalyzerChartPalette palette) => CreateCategoryAxes(null, buckets.Select(static bucket => bucket.Popcount.ToInvariant("D")).ToArray(), palette);

    private static Axis[] CreateCategoryAxes(string? name, string[] labels, AnalyzerChartPalette palette, double minStep = 1.0d) =>
    [
        // Exactly one unit per category: with a label step above 1, automatic bounds would pad the plot out to the next step.
        new Axis { Name = name, Labels = labels, MinLimit = -0.5d, MaxLimit = labels.Length - 0.5d, NamePaint = name == null ? null : new SolidColorPaint(palette.LabelColor), NameTextSize = 12.0d, LabelsPaint = new SolidColorPaint(palette.LabelColor), SeparatorsPaint = null, MinStep = minStep, UnitWidth = 1.0d, TextSize = 12.0d, Labeler = value => FormatIndexedAxisLabel(labels, value) }
    ];

    public static Axis[] CreatePopcountYAxes(IReadOnlyList<PopcountBucketViewModel> buckets, AnalyzerChartPalette palette) =>
    [
        CreateValueAxis(null, 0.0d, Math.Max(1.0d, buckets.Select(static bucket => bucket.CountValue).DefaultIfEmpty().Max() * 1.14d),
            1.0d, static value => value.ToInvariant("N0"), palette)
    ];

    public static Axis[] CreatePercentAxes(AnalyzerChartPalette palette) =>
        [CreateValueAxis(null, 0.0d, 1.0d, 0.25d, static value => value.ToInvariant("P0"), palette)];

    private static Axis CreateValueAxis(string? name, double minimum, double maximum, double minimumStep, Func<double, string> labeler, AnalyzerChartPalette palette) => new Axis
    {
        Name = name,
        MinLimit = minimum,
        MaxLimit = maximum,
        MinStep = minimumStep,
        NamePaint = name == null ? null : new SolidColorPaint(palette.LabelColor),
        NameTextSize = 12.0d,
        LabelsPaint = new SolidColorPaint(palette.LabelColor),
        SeparatorsPaint = new SolidColorPaint(palette.GridColor, 1.0f),
        TextSize = 12.0d,
        Labeler = labeler
    };

    /// <summary>
    /// Plots measured structures by memory (log) and time (linear or log). Only Pareto-optimal points carry a label;
    /// the others name themselves in the hover tooltip so close points never overprint.
    /// </summary>
    public static ISeries[] CreateTradeoffSeries(IReadOnlyList<(string Name, double Bytes, double Nanoseconds, bool IsPareto)> points, bool logTime, AnalyzerChartPalette palette)
    {
        List<ISeries> series = new List<ISeries>(points.Count + 1);
        ObservablePoint[] frontier = points.Where(static point => point.IsPareto)
                                           .OrderBy(static point => point.Bytes)
                                           .Select(point => new ObservablePoint(TradeoffBytes(point.Bytes), TradeoffTime(point.Nanoseconds, logTime)))
                                           .ToArray();

        if (frontier.Length > 1)
        {
            series.Add(new LineSeries<ObservablePoint>
            {
                Name = "Pareto front",
                Values = frontier,
                Fill = null,
                GeometrySize = 0.0d,
                LineSmoothness = 0.0d,
                IsHoverable = false,
                AnimationsSpeed = TimeSpan.Zero,
                Stroke = new SolidColorPaint(palette.EntropyColor, 1.5f) { PathEffect = new DashEffect([4.0f, 3.0f]) }
            });
        }

        foreach ((string name, double bytes, double nanoseconds, bool isPareto) in points)
        {
            series.Add(new ScatterSeries<ObservablePoint>
            {
                Name = name,
                Values =
                [
                    new ChartToolTipPoint(TradeoffBytes(bytes), TradeoffTime(nanoseconds, logTime), name,
                        [new ChartToolTipRow("Memory", AnalyzerNumberFormat.FormatBytes(bytes)), new ChartToolTipRow("Time / query", FormatQueryTime(nanoseconds))])
                ],
                GeometrySize = 12.0d,

                // The chart is rebuilt after every benchmark result; points appear in place instead of animating in.
                AnimationsSpeed = TimeSpan.Zero,
                Fill = isPareto ? new SolidColorPaint(palette.ValueColor) : null,
                Stroke = new SolidColorPaint(isPareto ? palette.ValueColor : palette.LabelColor, 2.0f),
                DataLabelsPaint = isPareto ? new SolidColorPaint(palette.LabelColor) : null,
                DataLabelsSize = 12.0d,
                DataLabelsPosition = DataLabelsPosition.Right,
                DataLabelsFormatter = _ => name
            });
        }

        return series.ToArray();
    }

    public static Axis[] CreateTradeoffXAxes(IReadOnlyList<(string Name, double Bytes, double Nanoseconds, bool IsPareto)> points, AnalyzerChartPalette palette)
    {
        double minimum = points.Min(static point => TradeoffBytes(point.Bytes));
        double maximum = points.Max(static point => TradeoffBytes(point.Bytes));
        double padding = Math.Max(0.15d, (maximum - minimum) * 0.15d);
        return [CreateValueAxis("Estimated memory usage (log)", minimum - padding, maximum + padding, 0.0d, static value => AnalyzerNumberFormat.FormatBytes(Math.Pow(10.0d, value), "0.#"), palette)];
    }

    /// <summary>A log axis spans every point; a linear axis spans the Pareto points so the frontier is not flattened by slow outliers.</summary>
    public static Axis[] CreateTradeoffYAxes(IReadOnlyList<(string Name, double Bytes, double Nanoseconds, bool IsPareto)> points, bool logTime, AnalyzerChartPalette palette)
    {
        if (logTime)
        {
            double low = points.Min(static point => TradeoffTime(point.Nanoseconds, true));
            double high = points.Max(static point => TradeoffTime(point.Nanoseconds, true));
            double logPadding = Math.Max(0.1d, (high - low) * 0.1d);
            return [CreateValueAxis("Time / query (log)", low - logPadding, high + logPadding, 1.0d, static value => AnalyzerNumberFormat.FormatDuration(Math.Pow(10.0d, value), "0.##"), palette)];
        }

        (string Name, double Bytes, double Nanoseconds, bool IsPareto)[] focus = points.Where(static point => point.IsPareto).ToArray();
        if (focus.Length == 0)
            focus = points.ToArray();
        double minimum = focus.Min(static point => point.Nanoseconds);
        double maximum = focus.Max(static point => point.Nanoseconds);
        double padding = Math.Max(Math.Max(maximum * 0.1d, (maximum - minimum) * 0.15d), 0.1d);
        return [CreateValueAxis("Time / query", Math.Max(0.0d, minimum - padding), maximum + padding, 0.0d, static value => AnalyzerNumberFormat.FormatDuration(value, "0.##"), palette)];
    }

    /// <summary>A per-query time in the largest fitting unit with three significant digits, for tooltips.</summary>
    internal static string FormatQueryTime(double nanoseconds)
    {
        if (nanoseconds <= 0.0d)
            return "below resolution";

        return AnalyzerNumberFormat.FormatDuration(nanoseconds, nanoseconds is >= 10.0d and < 1_000.0d ? "N1" : "N2");
    }

    /// <summary>Corrected times can be zero (below measurement resolution); the log axis floors them at 0.01 ns.</summary>
    // Conditional and single-value lookups have no table data; plot them at one byte on the log axis.
    private static double TradeoffBytes(double bytes) => Math.Log10(Math.Max(bytes, 1.0d));

    private static double TradeoffTime(double nanoseconds, bool logTime) => logTime ? Math.Log10(Math.Max(nanoseconds, 0.01d)) : nanoseconds;

    public static RectangularSection[] CreateBitGroupSections(int bitWidth, AnalyzerChartPalette palette)
    {
        if (bitWidth <= 4)
            return [];

        List<RectangularSection> sections = new List<RectangularSection>((bitWidth - 1) / 4);

        for (int boundary = 4; boundary < bitWidth; boundary += 4)
        {
            bool byteBoundary = boundary % 8 == 0;
            byte alpha = byteBoundary ? (byte)86 : (byte)38;
            SKColor color = palette.BoundaryColor.WithAlpha(alpha);
            double center = boundary - 0.5d;
            sections.Add(new RectangularSection
            {
                Xi = center - 0.02d,
                Xj = center + 0.02d,
                Fill = new SolidColorPaint(color),
                Stroke = null
            });
        }

        return sections.ToArray();
    }

    private static SKColor GetModelColor(ModelType type, byte alpha) => type switch
    {
        ModelType.Linear => new SKColor(249, 199, 79, alpha),
        ModelType.UniformRandom => new SKColor(72, 149, 239, alpha),
        ModelType.PiecewiseLinear => new SKColor(155, 93, 229, alpha),
        ModelType.Exponential => new SKColor(248, 150, 30, alpha),
        ModelType.PowerLaw => new SKColor(144, 190, 109, alpha),
        ModelType.BitPattern => new SKColor(67, 170, 139, alpha),
        ModelType.DenseRanges => new SKColor(239, 71, 111, alpha),
        ModelType.PeriodicGaps => new SKColor(244, 114, 182, alpha),
        _ => new SKColor(125, 135, 153, alpha)
    };

    private static bool ShouldUseOffsetChart(double minimum, double maximum) => Math.Abs(minimum) > MaxExactlyRepresentedInteger || Math.Abs(maximum) > MaxExactlyRepresentedInteger;

    private static ScatterSeries<ObservablePoint>? CreateSegmentBoundarySeries(ChartData chart,
                                                                               IReadOnlyList<IntMergedSegmentReport> segments,
                                                                               IReadOnlyList<IntegerSegmentStateItem> sourceSegments,
                                                                               AnalyzerChartPalette palette)
    {
        if (segments.Count <= 1)
            return null;

        List<ObservablePoint> points = new List<ObservablePoint>(segments.Count * 2);

        for (int i = 0; i < segments.Count; i++)
        {
            IntMergedSegmentReport segment = segments[i];
            decimal minimumValue = sourceSegments[segment.FirstSegmentIndex].MinimumValue;
            decimal maximumValue = sourceSegments[segment.LastSegmentIndex].MaximumValue;
            points.Add(CreateSegmentPoint(chart, segment.StartIndex, chart.ToChartValue(minimumValue), i, segment.ModelType, segment.AverageRecognitionScore,
                minimumValue.ToInvariant("N0")));
            points.Add(CreateSegmentPoint(chart, segment.EndIndex - 1, chart.ToChartValue(maximumValue), i, segment.ModelType, segment.AverageRecognitionScore,
                maximumValue.ToInvariant("N0")));
        }

        return new ScatterSeries<ObservablePoint>
        {
            Name = "Segment boundary values",
            Values = points.ToArray(),
            Fill = new SolidColorPaint(palette.ValueColor),
            Stroke = new SolidColorPaint(palette.GridColor, 1.0f),
            GeometrySize = 10.0d,
            ShowDataLabels = false,
            IsVisibleAtLegend = false
        };
    }

    private static ChartPoint[] CreateSampledPoints(int valueCount, Func<int, ChartPoint> createPoint)
    {
        int sampleCount = Math.Min(valueCount, MaxChartPointCount);
        ChartPoint[] points = new ChartPoint[sampleCount];

        for (int i = 0; i < sampleCount; i++)
        {
            int index = sampleCount == 1 ? 0 : (int)(((long)i * (valueCount - 1)) / (sampleCount - 1));
            points[i] = createPoint(index);
        }

        return points;
    }

    private static ObservablePoint[] CreateOverviewPoints(ChartData chart, string title, string valueLabel)
    {
        ObservablePoint[] result = new ObservablePoint[chart.Points.Count];

        for (int i = 0; i < result.Length; i++)
        {
            ChartPoint point = chart.Points[i];
            result[i] = new ChartToolTipPoint(point.Index, point.Value, title,
            [
                new ChartToolTipRow("Index", point.Index.ToInvariant("N0")),
                new ChartToolTipRow(valueLabel, point.ExactValue ?? chart.FormatValueAxisLabel(point.Value))
            ]);
        }

        return result;
    }

    private static double GetDistributionDisplayValue(ValueDistributionBucketViewModel bucket, bool usePercent) => usePercent ? bucket.Share : bucket.CountValue;

    private static (double MaximumValue, double LogMinimumLimit, double LogMaximumLimit) CalculateDistributionAxisRange(IReadOnlyList<ValueDistributionBucketViewModel> buckets,
                                                                                                                        bool usePercent)
    {
        double maximumValue = 0.0d;
        double minimumPositiveValue = double.MaxValue;

        for (int i = 0; i < buckets.Count; i++)
        {
            double value = GetDistributionDisplayValue(buckets[i], usePercent);
            maximumValue = Math.Max(maximumValue, value);

            if (value > 0.0d)
                minimumPositiveValue = Math.Min(minimumPositiveValue, value);
        }

        if (maximumValue <= 0.0d)
            return (0.0d, 0.0d, 1.0d);

        double minimumLimit = Math.Max(double.Epsilon, minimumPositiveValue * 0.8d);
        double maximumLimit = Math.Max(minimumPositiveValue * 1.2d, maximumValue * 1.14d);
        return (maximumValue, Math.Log10(minimumLimit), Math.Log10(maximumLimit));
    }

    private static string FormatDistributionAxisLabel(double value, bool usePercent) => usePercent ? value.ToInvariant("P0") : value.ToInvariant("N0");

    private static string FormatIntegerAxisLabel(double value) => Math.Round(value).ToInvariant("N0");

    private static string FormatIndexedAxisLabel(string[] labels, double value)
    {
        int index = (int)Math.Round(value);
        return index >= 0 && index < labels.Length ? labels[index] : string.Empty;
    }

    private static ChartToolTipRow[] CreateBitToolTipRows(BitDistributionBucketViewModel bucket, string unit = "values") =>
    [
        new ChartToolTipRow("Set " + unit, bucket.Count),
        new ChartToolTipRow("Total " + unit, bucket.TotalValueCount.ToInvariant("N0")),
        new ChartToolTipRow("Set ratio", bucket.Percent),
        new ChartToolTipRow("Entropy", bucket.EntropyPercent)
    ];
}