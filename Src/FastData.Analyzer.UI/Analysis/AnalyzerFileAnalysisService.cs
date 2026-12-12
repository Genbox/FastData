using Genbox.FastData.Library.Analysis.Orchestration;
using Genbox.FastData.Library.Analysis.Segments;
using Genbox.FastData.Library.Import;
using Genbox.FastData.Library.Import.Enums;
using Genbox.FastData.Library.Import.Interfaces;
using Genbox.FastData.Library.Import.Models;

namespace Genbox.FastData.Analyzer.UI.Analysis;

/// <summary>Reads data files and analyzes their values. The analysis library does not read files, so the Analyzer joins the two.</summary>
/// <remarks>Parsing and analysis are CPU-bound, so every step runs on the thread pool to keep the UI responsive.</remarks>
internal sealed class AnalyzerFileAnalysisService
{
    private readonly AnalyzerAnalysisService _analysisService;
    private readonly IFileImportService _fileService;

    public AnalyzerFileAnalysisService(IFileImportService? fileService = null, AnalyzerAnalysisConfig? config = null, SegmentAnalysisConfig? segmentConfig = null)
    {
        _fileService = fileService ?? new FileImportService();
        _analysisService = new AnalyzerAnalysisService(config, segmentConfig);
    }

    public Task<FileScanResult> ScanAsync(string filePath, CancellationToken token = default) => Task.Run(() => _fileService.ScanAsync(filePath, token).AsTask(), token);

    /// <summary>Reads a bounded preview of the file's physical lines.</summary>
    public Task<IReadOnlyList<string>> ReadPreviewAsync(string filePath, int maximumLineCount, CancellationToken token = default) => Task.Run(() => _fileService.ReadPreviewLinesAsync(filePath, maximumLineCount, token).AsTask(), token);

    /// <summary>Reads the scanned file as an array of the requested storage type, after checking the analysis memory budget.</summary>
    public Task<Array> LoadAsync(FileScanResult scanResult, StorageType storageType, CancellationToken token = default)
    {
        ArgumentNullException.ThrowIfNull(scanResult);

        if (scanResult.ValueCount < 0)
            throw new ArgumentException("The scan result has a negative value count.", nameof(scanResult));

        _analysisService.EnsureFitsMemoryBudget(storageType.ToTypeCode(), scanResult.ValueCount, scanResult.FileLength);
        return Task.Run(() => _fileService.ReadValuesAsync(scanResult, storageType, token).AsTask(), token);
    }

    /// <summary>Analyzes an array of a supported value type, reporting analysis progress from 0 to 1 (projection runs after the last report).</summary>
    /// <remarks>The array is sorted and deduplicated in place, so callers must not reuse it.</remarks>
    public Task<AnalysisResult> AnalyzeAsync(Array values, int segmentSize, IProgress<double>? progress = null, CancellationToken token = default) =>
        AnalyzeAsync(values, segmentSize, _analysisService.MergeConfig, progress, token);

    internal Task<AnalysisResult> AnalyzeAsync(Array values, int segmentSize, SegmentMergeConfig mergeConfig, IProgress<double>? progress, CancellationToken token) =>
        Task.Run(() =>
        {
            AnalyzerAnalysisService service = _analysisService.WithMergeConfig(mergeConfig);
            return AnalyzerAnalysisProjector.Project(service.AnalyzeValues(values, segmentSize, progress, token), segmentSize, mergeConfig, token);
        }, token);
}