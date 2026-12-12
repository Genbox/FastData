using System.ComponentModel.DataAnnotations;
using System.Globalization;
using System.Numerics;
using Genbox.FastData.Library.Analysis.Abstracts;
using Genbox.FastData.Library.Analysis.Data;
using Genbox.FastData.Library.Analysis.Reports;
using Genbox.FastData.Library.Analysis.Segments;
using Genbox.FastData.Library.Analysis.Stats;

namespace Genbox.FastData.Library.Analysis.Orchestration;

public sealed class AnalyzerAnalysisService
{
    private readonly AnalyzerAnalysisConfig _config;
    private readonly SegmentAnalysisConfig _segmentConfig;

    public AnalyzerAnalysisService(AnalyzerAnalysisConfig? config = null, SegmentAnalysisConfig? segmentConfig = null, SegmentMergeConfig? mergeConfig = null)
    {
        _config = config ?? new AnalyzerAnalysisConfig();
        _segmentConfig = segmentConfig ?? new SegmentAnalysisConfig();
        MergeConfig = mergeConfig ?? new SegmentMergeConfig();

        Validator.ValidateObject(_config, new ValidationContext(_config), true);
        Validator.ValidateObject(_segmentConfig, new ValidationContext(_segmentConfig), true);
        Validator.ValidateObject(MergeConfig, new ValidationContext(MergeConfig), true);
    }

    internal SegmentMergeConfig MergeConfig { get; }

    internal AnalyzerAnalysisService WithMergeConfig(SegmentMergeConfig config) =>
        config == MergeConfig ? this : new AnalyzerAnalysisService(_config, _segmentConfig, config);

    /// <summary>Throws when analyzing <paramref name="valueCount" /> values of <paramref name="typeCode" />, read from <paramref name="sourceBytes" /> bytes of text, would exceed <see cref="AnalyzerAnalysisConfig.PeakMemoryBudgetBytes" />. Call it before loading the values.</summary>
    public void EnsureFitsMemoryBudget(TypeCode typeCode, long valueCount, long sourceBytes)
    {
        long estimatedBytes = AnalyzerAnalysisConfig.EstimatePeakMemoryBytes(typeCode, valueCount, sourceBytes);

        if (estimatedBytes > _config.PeakMemoryBudgetBytes)
            throw new InvalidOperationException($"The estimated peak memory for analyzing {valueCount.ToString("N0", CultureInfo.InvariantCulture)} {typeCode} values is {estimatedBytes.ToString("N0", CultureInfo.InvariantCulture)} bytes, exceeding the configured analyzer budget of {_config.PeakMemoryBudgetBytes.ToString("N0", CultureInfo.InvariantCulture)} bytes. Split the input or increase AnalyzerAnalysisConfig.PeakMemoryBudgetBytes.");
    }

    /// <summary>Analyzes an array of a supported storage type. The array is sorted and deduplicated in place, so callers must not reuse it.</summary>
    public AnalyzerAnalysisResult AnalyzeValues(Array values, int segmentSize, CancellationToken token = default) => AnalyzeValues(values, segmentSize, null, token);

    /// <summary>Analyzes an array like <see cref="AnalyzeValues(Array, int, CancellationToken)" />, reporting progress from 0 to 1.</summary>
    public AnalyzerAnalysisResult AnalyzeValues(Array values, int segmentSize, IProgress<double>? progress, CancellationToken token = default)
    {
        ArgumentNullException.ThrowIfNull(values);
        ArgumentOutOfRangeException.ThrowIfLessThan(segmentSize, SegmentAnalysisConfig.MinimumSegmentSize);
        SegmentAnalysisConfig config = _segmentConfig with { SegmentSize = segmentSize };
        AnalysisProgress tracker = new AnalysisProgress(progress);

        // Dispatch on the exact element type: the runtime treats byte[] as sbyte[] (and likewise for other same-size integers) in type tests.
        return Type.GetTypeCode(values.GetType().GetElementType()) switch
        {
            TypeCode.SByte => AnalyzeIntegerValues((sbyte[])values, config, tracker, token),
            TypeCode.Byte => AnalyzeIntegerValues((byte[])values, config, tracker, token),
            TypeCode.Int16 => AnalyzeIntegerValues((short[])values, config, tracker, token),
            TypeCode.UInt16 => AnalyzeIntegerValues((ushort[])values, config, tracker, token),
            TypeCode.Int32 => AnalyzeIntegerValues((int[])values, config, tracker, token),
            TypeCode.UInt32 => AnalyzeIntegerValues((uint[])values, config, tracker, token),
            TypeCode.Int64 => AnalyzeIntegerValues((long[])values, config, tracker, token),
            TypeCode.UInt64 => AnalyzeIntegerValues((ulong[])values, config, tracker, token),
            TypeCode.Single => AnalyzeFloatingPointValues((float[])values, config, tracker, token),
            TypeCode.Double => AnalyzeFloatingPointValues((double[])values, config, tracker, token),
            TypeCode.String => AnalyzeStringValues((string[])values, tracker, token),
            _ => throw new NotSupportedException($"{values.GetType().Name} is not a supported analyzer value type.")
        };
    }

    private IntegerAnalyzerAnalysisResult<T> AnalyzeIntegerValues<T>(T[] values, SegmentAnalysisConfig config, AnalysisProgress progress, CancellationToken token) where T : struct, IBinaryInteger<T>
    {
        (PreparedDataset<T> dataset, IntAnalysisReport<T> overall, IntSegmentReport<T>[] segments) = AnalyzeSegmentedValues(values, new IntAnalyzer<T>(), static segment => segment.Analysis, IntAnalyzer<T>.Analyze, config, progress, token);

        IReadOnlyList<IntMergedSegmentReport> regions = [];
        if (segments.Length > 0)
            regions = SegmentMerger.Merge(segments, MergeConfig, token);

        SegmentSummaryStats summary = SegmentSummaryAnalyzer.AnalyzeInteger(regions, token);
        progress.Report(AnalysisProgress.Completed);
        return new IntegerAnalyzerAnalysisResult<T>(dataset, overall, segments, regions, summary);
    }

    private static FloatingPointAnalyzerAnalysisResult<T> AnalyzeFloatingPointValues<T>(T[] values, SegmentAnalysisConfig config, AnalysisProgress progress, CancellationToken token) where T : struct, IFloatingPointIeee754<T>
    {
        // Sorting, normalization, and the exact mean are only defined for finite values.
        foreach (T value in values)
        {
            if (!T.IsFinite(value))
                throw new ArgumentException("Floating-point values must be finite.", nameof(values));
        }

        (PreparedDataset<T> dataset, FloatAnalysisReport<T> overall, FloatSegmentReport<T>[] segments) = AnalyzeSegmentedValues(values, new FloatAnalyzer<T>(), static segment => segment.Analysis, FloatAnalyzer<T>.Analyze, config, progress, token);

        SegmentSummaryStats summary = SegmentSummaryAnalyzer.AnalyzeFloatingPoint(segments, token);
        progress.Report(AnalysisProgress.Completed);
        return new FloatingPointAnalyzerAnalysisResult<T>(dataset, overall, segments, summary);
    }

    private static (PreparedDataset<T> Dataset, TReport OverallAnalysis, TSegmentReport[] Segments) AnalyzeSegmentedValues<T, TSegmentReport, TReport>(T[] values, IDataAnalyzer<T, TSegmentReport> analyzer, Func<TSegmentReport, TReport> getSegmentAnalysis, Func<ReadOnlyMemory<T>, CancellationToken, TReport> analyze, SegmentAnalysisConfig config, AnalysisProgress progress, CancellationToken token)
    {
        PreparedDataset<T> dataset = DatasetPreparer.Prepare(values, token: token);
        T[] uniqueValues = dataset.UniqueValues;
        progress.Report(AnalysisProgress.Prepared);

        EnsureEnoughUniqueValues(uniqueValues.Length);
        int segmentCount = 0;
        if (uniqueValues.Length >= SegmentAnalysisConfig.MinimumSegmentSize)
            segmentCount = SegmentPlanner.GetSegmentCount(uniqueValues.Length, config.SegmentSize);

        progress.StartSegments(segmentCount);

        // A single segment covers the complete input, so its analysis is the overall analysis.
        if (segmentCount == 1)
        {
            TSegmentReport[] single = DataAnalyzer.Analyze(uniqueValues, analyzer, config, progress.SegmentCompleted, token);
            progress.Report(AnalysisProgress.Analyzed);
            return (dataset, getSegmentAnalysis(single[0]), single);
        }

        // The overall analysis is single-threaded and independent of the segments, so run it alongside the parallel segment
        // analysis instead of after it, unless the configuration asks for sequential analysis.
        if (segmentCount == 0 || config.MaxDegreeOfParallelism == 1)
        {
            TSegmentReport[] sequential = [];
            if (segmentCount > 0)
                sequential = DataAnalyzer.Analyze(uniqueValues, analyzer, config, progress.SegmentCompleted, token);

            TReport analysis = analyze(uniqueValues, token);
            progress.Report(AnalysisProgress.Analyzed);
            return (dataset, analysis, sequential);
        }

        Task<TReport> overallTask = Task.Run(() => analyze(uniqueValues, token), token);
        TSegmentReport[] segments;

        try
        {
            segments = DataAnalyzer.Analyze(uniqueValues, analyzer, config, progress.SegmentCompleted, token);
        }
        catch
        {
            // Observe the overall task's outcome so a second failure is not reported as unobserved.
            _ = overallTask.ContinueWith(static task => task.Exception, CancellationToken.None, TaskContinuationOptions.OnlyOnFaulted, TaskScheduler.Default);
            throw;
        }

#pragma warning disable VSTHRD002 // AnalyzeValues is synchronous; the task is CPU-bound and captures no context, so waiting cannot deadlock.
        TReport overall = overallTask.GetAwaiter().GetResult();
#pragma warning restore VSTHRD002
        progress.Report(AnalysisProgress.Analyzed);
        return (dataset, overall, segments);
    }

    private static StringAnalyzerAnalysisResult AnalyzeStringValues(string[] values, AnalysisProgress progress, CancellationToken token)
    {
        PreparedDataset<string> dataset = DatasetPreparer.Prepare(values, StringComparer.Ordinal, token);
        progress.Report(AnalysisProgress.Prepared);
        EnsureEnoughUniqueValues(dataset.UniqueCount);
        StringAnalysisReport analysis = StringAnalyzer.Analyze(dataset.UniqueValues, token);
        progress.Report(AnalysisProgress.Completed);
        return new StringAnalyzerAnalysisResult(dataset, analysis);
    }

    private static void EnsureEnoughUniqueValues(int uniqueCount)
    {
        if (uniqueCount == 0)
            throw new InvalidOperationException("No values were provided for analysis.");

        if (uniqueCount < 2)
            throw new InvalidOperationException("At least two unique values are required for analysis.");
    }
}