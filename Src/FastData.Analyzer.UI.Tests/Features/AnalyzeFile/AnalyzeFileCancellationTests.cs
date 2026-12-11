using System.Diagnostics.CodeAnalysis;
using Genbox.FastData.Library.Analysis.Orchestration;
using Genbox.FastData.Library.Analysis.Segments;
using Genbox.FastData.Analyzer.UI.Analysis;
using Genbox.FastData.Analyzer.UI.Features.AnalyzeFile;
using Genbox.FastData.Analyzer.UI.Tests.Code;
using Genbox.FastData.Library.Import;
using Genbox.FastData.Library.Import.Enums;
using Genbox.FastData.Library.Import.Interfaces;
using Genbox.FastData.Library.Import.Models;

namespace Genbox.FastData.Analyzer.UI.Tests.Features.AnalyzeFile;

public class AnalyzeFileCancellationTests
{
    [Fact]
    [SuppressMessage("Usage", "VSTHRD003:Avoid awaiting foreign Tasks", Justification = "The test owns the TaskCompletionSource or task being awaited; awaiting it is how the test sequences the operation.")]
    public async Task NewSelectionAndCancel_CancelOwnedScanOperations()
    {
        using TempFile file = TempFile.Create("1\n2\n");
        using BlockingScanService fileService = new BlockingScanService();
        using AnalyzeFileViewModel viewModel = CreateViewModel(fileService);

        Task first = viewModel.SelectFilePathAsync(file.FilePath, TestContext.Current.CancellationToken);
        await fileService.WaitForCallAsync(TestContext.Current.CancellationToken);
        Assert.True(viewModel.IsScanning);
        Assert.Equal(AnalysisRunState.Scanning, viewModel.AnalysisState);
        Assert.Equal("Scanning...", viewModel.Status);

        Task second = viewModel.SelectFilePathAsync(file.FilePath, TestContext.Current.CancellationToken);
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => first);
        await fileService.WaitForCallAsync(TestContext.Current.CancellationToken);

        viewModel.CancelAnalyzeCommand.Execute(null);

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => second);
    }

    [Fact]
    public async Task CancelAnalyze_CancelsParsingInsideFileService()
    {
        using TempFile file = TempFile.Create("1\n2\n");
        using BlockingParseService fileService = new BlockingParseService();
        using AnalyzeFileViewModel viewModel = CreateViewModel(fileService);
        await viewModel.SelectFilePathAsync(file.FilePath, TestContext.Current.CancellationToken);

        Task analyze = viewModel.AnalyzeCommand.ExecuteAsync(null);
        await fileService.ParseStarted.WaitAsync(TestContext.Current.CancellationToken);
        Assert.Equal(AnalysisRunState.Parsing, viewModel.AnalysisState);
        Assert.Equal("Parsing...", viewModel.Status);

        viewModel.CancelAnalyzeCommand.Execute(null);
        await analyze;

        Assert.Equal(AnalysisRunState.Canceled, viewModel.AnalysisState);
        Assert.Equal("Parsing canceled.", viewModel.DetailedSummary);
    }

    [Fact]
    public async Task DataTypeChanges_DoNotRescanSelectedFile()
    {
        using TempFile file = TempFile.Create("1\n2\n");
        CountingFileService fileService = new CountingFileService();
        using AnalyzeFileViewModel viewModel = CreateViewModel(fileService);
        await viewModel.SelectFilePathAsync(file.FilePath, TestContext.Current.CancellationToken);
        Assert.Equal(1, fileService.ScanCallCount);

        viewModel.SelectedDataType = StorageType.String;
        viewModel.SelectedDataType = StorageType.UInt16;
        viewModel.SelectedDataType = StorageType.None;

        Assert.Equal(1, fileService.ScanCallCount);
        Assert.Equal(StorageType.Byte, viewModel.DetectedDataType);
        Assert.Equal(StorageType.Byte, viewModel.EffectiveStorageType);
        Assert.True(viewModel.HasPendingAnalysis);
    }

    [Fact]
    public async Task NewSelection_CancelsParsingWithoutPublishingTheOldFile()
    {
        using TempFile firstFile = TempFile.Create("1\n2\n");
        using TempFile secondFile = TempFile.Create("1\n2\n");
        using BlockingParseService fileService = new BlockingParseService();
        int appliedReportCount = 0;
        using AnalyzeFileViewModel viewModel = ViewModels.Analyze(null,
            new AnalyzerFileAnalysisService(fileService),
            new SegmentAnalysisConfig(),
            (_, _, _) =>
            {
                appliedReportCount++;
                return Task.FromResult(true);
            });
        await viewModel.SelectFilePathAsync(firstFile.FilePath, TestContext.Current.CancellationToken);
        Task analyze = viewModel.AnalyzeCommand.ExecuteAsync(null);
        await fileService.ParseStarted.WaitAsync(TestContext.Current.CancellationToken);

        await viewModel.SelectFilePathAsync(secondFile.FilePath, TestContext.Current.CancellationToken);
        await analyze;

        Assert.Equal(Path.GetFullPath(secondFile.FilePath), viewModel.SelectedFilePath);
        Assert.Equal(secondFile.FileName, viewModel.DataSource);
        Assert.Equal(AnalysisRunState.Ready, viewModel.AnalysisState);
        Assert.Equal("Ready", viewModel.Status);
        Assert.True(viewModel.HasPendingAnalysis);
        Assert.Equal(0, appliedReportCount);
    }

    private static AnalyzeFileViewModel CreateViewModel(IFileImportService fileService) => ViewModels.Analyze(null, new AnalyzerFileAnalysisService(fileService), new SegmentAnalysisConfig(), static (_, _, _) => Task.CompletedTask);

    private sealed class BlockingScanService : IFileImportService, IDisposable
    {
        private readonly SemaphoreSlim _calls = new SemaphoreSlim(0);

        public void Dispose() => _calls.Dispose();

        public async ValueTask<FileScanResult> ScanAsync(string filePath, CancellationToken token = default)
        {
            _calls.Release();
            await Task.Delay(Timeout.InfiniteTimeSpan, token);
            throw new InvalidOperationException("The blocking scan should only complete through cancellation.");
        }

        public ValueTask<T[]> ReadValuesAsync<T>(FileScanResult scanResult, CancellationToken token = default) => throw new InvalidOperationException("Parsing should not start while scanning is blocked.");

        public ValueTask<T[]> ReadValuesAsync<T>(string filePath, CancellationToken token = default) => throw new InvalidOperationException("Parsing should not start while scanning is blocked.");

        public ValueTask<DataLoaderResult> ReadValuesAsync<T>(string filePath, Action<T, long> handler, CancellationToken token = default) => throw new InvalidOperationException("Parsing should not start while scanning is blocked.");

        public ValueTask<Array> ReadValuesAsync(FileScanResult scanResult, StorageType storageType, CancellationToken token = default) => throw new InvalidOperationException("Parsing should not start while scanning is blocked.");

        public ValueTask<Array> ReadValuesAsync(string filePath, StorageType storageType, CancellationToken token = default) => throw new InvalidOperationException("Parsing should not start while scanning is blocked.");

        public ValueTask<IReadOnlyList<string>> ReadPreviewLinesAsync(string filePath, int maximumLineCount, CancellationToken token = default) => ValueTask.FromResult<IReadOnlyList<string>>([]);

        public Task WaitForCallAsync(CancellationToken token) => _calls.WaitAsync(token);
    }

    private sealed class BlockingParseService : IFileImportService, IDisposable
    {
        private readonly TaskCompletionSource<bool> _parseStarted = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);

        [SuppressMessage("Usage", "VSTHRD003:Avoid awaiting foreign Tasks", Justification = "The test owns the TaskCompletionSource or task being awaited; awaiting it is how the test sequences the operation.")]
        public Task ParseStarted => _parseStarted.Task;

        public void Dispose() => _parseStarted.TrySetCanceled(TestContext.Current.CancellationToken);

        public ValueTask<FileScanResult> ScanAsync(string filePath, CancellationToken token = default)
        {
            FileInfo file = new FileInfo(filePath);
            FileScanResult result = new FileScanResult(Path.GetFullPath(filePath), TextEncoding.Utf8, StorageType.Byte, 2, 2, file.Length);
            return ValueTask.FromResult(result);
        }

        public ValueTask<T[]> ReadValuesAsync<T>(FileScanResult scanResult, CancellationToken token = default) => throw new InvalidOperationException("The analyzer loads scanned files through the storage type reader.");

        public ValueTask<T[]> ReadValuesAsync<T>(string filePath, CancellationToken token = default) => throw new InvalidOperationException("The analyzer loads scanned files through the scan result.");

        public ValueTask<DataLoaderResult> ReadValuesAsync<T>(string filePath, Action<T, long> handler, CancellationToken token = default) => throw new InvalidOperationException("The analyzer loads scanned files through the scan result.");

        public async ValueTask<Array> ReadValuesAsync(FileScanResult scanResult, StorageType storageType, CancellationToken token = default)
        {
            _parseStarted.TrySetResult(true);
            await Task.Delay(Timeout.InfiniteTimeSpan, token);
            throw new InvalidOperationException("The blocking parse should only complete through cancellation.");
        }

        public ValueTask<Array> ReadValuesAsync(string filePath, StorageType storageType, CancellationToken token = default) => throw new InvalidOperationException("The analyzer loads scanned files through the scan result.");

        public ValueTask<IReadOnlyList<string>> ReadPreviewLinesAsync(string filePath, int maximumLineCount, CancellationToken token = default) => ValueTask.FromResult<IReadOnlyList<string>>([]);
    }

    private sealed class CountingFileService : IFileImportService
    {
        private readonly FileImportService _inner = new FileImportService();

        public int ScanCallCount { get; private set; }

        public ValueTask<FileScanResult> ScanAsync(string filePath, CancellationToken token = default)
        {
            ScanCallCount++;
            return _inner.ScanAsync(filePath, token);
        }

        public ValueTask<T[]> ReadValuesAsync<T>(FileScanResult scanResult, CancellationToken token = default) => _inner.ReadValuesAsync<T>(scanResult, token);

        public ValueTask<T[]> ReadValuesAsync<T>(string filePath, CancellationToken token = default) => _inner.ReadValuesAsync<T>(filePath, token);

        public ValueTask<DataLoaderResult> ReadValuesAsync<T>(string filePath, Action<T, long> handler, CancellationToken token = default) => _inner.ReadValuesAsync(filePath, handler, token);

        public ValueTask<Array> ReadValuesAsync(FileScanResult scanResult, StorageType storageType, CancellationToken token = default) => _inner.ReadValuesAsync(scanResult, storageType, token);

        public ValueTask<Array> ReadValuesAsync(string filePath, StorageType storageType, CancellationToken token = default) => _inner.ReadValuesAsync(filePath, storageType, token);

        public ValueTask<IReadOnlyList<string>> ReadPreviewLinesAsync(string filePath, int maximumLineCount, CancellationToken token = default) => _inner.ReadPreviewLinesAsync(filePath, maximumLineCount, token);
    }
}