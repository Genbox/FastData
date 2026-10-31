using System.ComponentModel.DataAnnotations;
using System.Globalization;
using System.Numerics;
using Genbox.FastData.Library.Analysis.Abstracts;
using Genbox.FastData.Library.Analysis.Analysis;
using Genbox.FastData.Library.Analysis.Analysis.Reports;
using Genbox.FastData.Library.Analysis.Analysis.Stats;
using Genbox.FastData.Library.Analysis.Data;
using Genbox.FastData.Library.Analysis.Segments;
using Genbox.FastData.Library.Import;
using Genbox.FastData.Library.Import.Enums;
using Genbox.FastData.Library.Import.Interfaces;
using Genbox.FastData.Library.Import.Models;

namespace Genbox.FastData.Library.Analysis.Orchestration;

public sealed class AnalyzerAnalysisService
{
    private readonly AnalyzerAnalysisConfig _config;
    private readonly IFileImportService _fileService;
    private readonly SegmentMergeConfig _mergeConfig;
    private readonly SegmentAnalysisConfig _segmentConfig;

    public AnalyzerAnalysisService(IFileImportService? fileService = null, AnalyzerAnalysisConfig? config = null, SegmentAnalysisConfig? segmentConfig = null, SegmentMergeConfig? mergeConfig = null)
    {
        _fileService = fileService ?? new FileImportService();
        _config = config ?? new AnalyzerAnalysisConfig();
        _segmentConfig = segmentConfig ?? new SegmentAnalysisConfig();
        _mergeConfig = mergeConfig ?? new SegmentMergeConfig();

        Validator.ValidateObject(_config, new ValidationContext(_config), true);
        Validator.ValidateObject(_segmentConfig, new ValidationContext(_segmentConfig), true);
        Validator.ValidateObject(_mergeConfig, new ValidationContext(_mergeConfig), true);
    }

    public ValueTask<FileScanResult> ScanFileAsync(string filePath, CancellationToken token = default) => _fileService.ScanAsync(filePath, token);

    /// <summary>Reads a bounded preview of the file's physical lines.</summary>
    public ValueTask<IReadOnlyList<string>> ReadPreviewLinesAsync(string filePath, int maximumLineCount, CancellationToken token = default) => _fileService.ReadPreviewLinesAsync(filePath, maximumLineCount, token);

    /// <summary>Reads the scanned file as an array of the requested storage type.</summary>
    public async ValueTask<Array> LoadValuesAsync(FileScanResult scanResult, StorageType storageType, CancellationToken token = default)
    {
        ArgumentNullException.ThrowIfNull(scanResult);
        EnsureLoadFitsMemoryBudget(scanResult, storageType);

        return storageType switch
        {
            StorageType.SByte => await _fileService.ReadValuesAsync<sbyte>(scanResult, token).ConfigureAwait(false),
            StorageType.Byte => await _fileService.ReadValuesAsync<byte>(scanResult, token).ConfigureAwait(false),
            StorageType.Int16 => await _fileService.ReadValuesAsync<short>(scanResult, token).ConfigureAwait(false),
            StorageType.UInt16 => await _fileService.ReadValuesAsync<ushort>(scanResult, token).ConfigureAwait(false),
            StorageType.Int32 => await _fileService.ReadValuesAsync<int>(scanResult, token).ConfigureAwait(false),
            StorageType.UInt32 => await _fileService.ReadValuesAsync<uint>(scanResult, token).ConfigureAwait(false),
            StorageType.Int64 => await _fileService.ReadValuesAsync<long>(scanResult, token).ConfigureAwait(false),
            StorageType.UInt64 => await _fileService.ReadValuesAsync<ulong>(scanResult, token).ConfigureAwait(false),
            StorageType.Single => await _fileService.ReadValuesAsync<float>(scanResult, token).ConfigureAwait(false),
            StorageType.Double => await _fileService.ReadValuesAsync<double>(scanResult, token).ConfigureAwait(false),
            StorageType.String => await _fileService.ReadValuesAsync<string>(scanResult, token).ConfigureAwait(false),
            _ => throw new ArgumentOutOfRangeException(nameof(storageType), storageType, "A concrete storage type is required for parsing.")
        };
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
            _ => throw new NotSupportedException($"{values.GetType().Name} is not a supported analyzer storage type.")
        };
    }

    /// <summary>Reads the scanned file as the requested storage type and analyzes it.</summary>
    public async ValueTask<AnalyzerAnalysisResult> AnalyzeFileAsync(FileScanResult scanResult, StorageType storageType, int segmentSize, CancellationToken token = default)
    {
        // Validate before loading so a bad segment size does not cost a complete file read.
        ArgumentOutOfRangeException.ThrowIfLessThan(segmentSize, SegmentAnalysisConfig.MinimumSegmentSize);
        Array values = await LoadValuesAsync(scanResult, storageType, token).ConfigureAwait(false);
        return AnalyzeValues(values, segmentSize, token);
    }

    private IntegerAnalyzerAnalysisResult<T> AnalyzeIntegerValues<T>(T[] values, SegmentAnalysisConfig config, AnalysisProgress progress, CancellationToken token) where T : struct, IBinaryInteger<T>
    {
        (PreparedDataset<T> dataset, IntAnalysisReport<T> overall, IntSegmentReport<T>[] segments) = AnalyzeSegmentedValues(values, new IntAnalyzer<T>(), static segment => segment.Analysis, IntAnalyzer<T>.Analyze, config, progress, token);

        IReadOnlyList<IntMergedSegmentReport> regions = [];
        if (segments.Length > 0)
            regions = SegmentMerger.Merge(segments, _mergeConfig, token);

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

    private void EnsureLoadFitsMemoryBudget(FileScanResult scanResult, StorageType storageType)
    {
        long estimatedBytes = AnalyzerAnalysisConfig.EstimatePeakMemoryBytes(scanResult, storageType);

        if (estimatedBytes > _config.PeakMemoryBudgetBytes)
            throw new InvalidOperationException($"The estimated peak memory for loading {scanResult.ValueCount.ToString("N0", CultureInfo.InvariantCulture)} {storageType} values is {estimatedBytes.ToString("N0", CultureInfo.InvariantCulture)} bytes, exceeding the configured analyzer budget of {_config.PeakMemoryBudgetBytes.ToString("N0", CultureInfo.InvariantCulture)} bytes. Split the file or increase AnalyzerAnalysisConfig.PeakMemoryBudgetBytes.");
    }

    private static void EnsureEnoughUniqueValues(int uniqueCount)
    {
        if (uniqueCount == 0)
            throw new InvalidOperationException("No values were found in the selected file.");

        if (uniqueCount < 2)
            throw new InvalidOperationException("At least two unique values are required for analysis.");
    }
}