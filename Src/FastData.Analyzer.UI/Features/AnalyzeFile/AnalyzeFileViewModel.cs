using System.ComponentModel;
using System.Diagnostics;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Genbox.FastData.Library.Analysis.Metadata;
using Genbox.FastData.Library.Analysis.Orchestration;
using Genbox.FastData.Library.Analysis.Segments;
using Genbox.FastData.Analyzer.UI.Analysis;
using Genbox.FastData.Analyzer.UI.Presentation;
using Genbox.FastData.Analyzer.UI.Presentation.Validation;
using Genbox.FastData.Library.Import.Enums;
using Genbox.FastData.Library.Import.Models;
using AnalysisTextEncoding = Genbox.FastData.Library.Import.Enums.TextEncoding;

namespace Genbox.FastData.Analyzer.UI.Features.AnalyzeFile;

internal sealed partial class AnalyzeFileViewModel : DialogViewModel, IDisposable
{
    private const int PreviewLineCount = 6;
    private readonly AnalyzerFileAnalysisService _analysisService;
    private readonly Func<AnalysisResult, FileScanResult, CancellationToken, Task> _applyReport;
    private readonly IFileSelectionPicker _fileSelectionPicker;
    private readonly Func<SegmentMergeConfig> _getMergeConfig;
    private readonly LatestOperation _operations = new LatestOperation();
    private bool _disposed;

    internal AnalyzeFileViewModel(IFileSelectionPicker fileSelectionPicker, AnalyzerFileAnalysisService analysisService, SegmentAnalysisConfig segmentConfig, Func<SegmentMergeConfig> getMergeConfig, Func<AnalysisResult, FileScanResult, CancellationToken, Task> applyReport)
    {
        ArgumentNullException.ThrowIfNull(analysisService);
        ArgumentNullException.ThrowIfNull(segmentConfig);
        ArgumentNullException.ThrowIfNull(applyReport);

        _fileSelectionPicker = fileSelectionPicker;
        _analysisService = analysisService;
        _applyReport = applyReport;
        _getMergeConfig = getMergeConfig;
        SegmentSize = segmentConfig.SegmentSize;
        ErrorsChanged += OnErrorsChanged;
        SegmentSizeInput = segmentConfig.SegmentSize;
    }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Status), nameof(SelectedFileSize), nameof(SelectedFileDetails), nameof(HasSuccessfulAnalysis), nameof(IsScanning), nameof(IsAnalyzing), nameof(IsRefining), nameof(IsBusy), nameof(CanEditAnalysisSettings), nameof(CanSelectDataType))]
    [NotifyCanExecuteChangedFor(nameof(SelectFileCommand), nameof(AnalyzeCommand), nameof(CancelAnalyzeCommand))]
    public partial AnalysisRunState AnalysisState { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasDetailedSummary))]
    public partial string DetailedSummary { get; set; } = string.Empty;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(AnalyzeCommand))]
    public partial bool HasPendingAnalysis { get; set; }

    [ObservableProperty]
    public partial TimeSpan? LastAnalysisDuration { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(SelectedFilePath), nameof(DataSource))]
    public partial string PendingFilePath { get; set; } = string.Empty;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasPreview))]
    [NotifyPropertyChangedFor(nameof(PreviewCaption))]
    public partial IReadOnlyList<FilePreviewLine> PreviewLines { get; set; } = [];

    /// <summary>Progress (0 to 1) of the full analysis that replaces a published sample.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Status), nameof(RefineProgressText))]
    public partial double RefineProgress { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasSelectedFile), nameof(SelectedFilePath), nameof(DataSource), nameof(SelectedFileSize), nameof(SelectedFileDetails), nameof(DetectedDataType), nameof(DetectedEncoding), nameof(DetectedEncodingText), nameof(PhysicalLineCount), nameof(PhysicalLineCountText), nameof(ValueCount), nameof(ValueCountText), nameof(CanEditAnalysisSettings))]
    public partial FileScanResult? ScanResult { get; set; }

    public int SegmentSize { get; private set; }

    [ObservableProperty]
    [WholeNumberRange(SegmentAnalysisConfig.MinimumSegmentSize, SegmentPlanner.MaximumSegmentSize, "Segment size")]
    public partial decimal? SegmentSizeInput { get; set; }

    [ObservableProperty]
    public partial string SegmentSizeRecommendation { get; set; } = string.Empty;

    [ObservableProperty]
    public partial StorageType SelectedDataType { get; set; } = StorageType.None;

    // Char is an importer type the analysis library does not support.
    public StorageType[] DataTypeOptions { get; } = Array.FindAll(Enum.GetValues<StorageType>(), static type => type != StorageType.Char);
    public static decimal MinimumSegmentSize => SegmentAnalysisConfig.MinimumSegmentSize;
    public static decimal MaximumSegmentSize => SegmentPlanner.MaximumSegmentSize;
    public bool HasSelectedFile => ScanResult != null;
    public StorageType? DetectedDataType => ScanResult?.DetectedStorageType;
    public AnalysisTextEncoding? DetectedEncoding => ScanResult?.SourceEncoding;
    public long? PhysicalLineCount => ScanResult?.PhysicalLineCount;
    public int? ValueCount => ScanResult?.ValueCount;
    public string SelectedFilePath => ScanResult?.FilePath ?? PendingFilePath;
    public string DataSource => SelectedFilePath.Length == 0 ? "No file selected." : Path.GetFileName(SelectedFilePath);

    public string SelectedFileSize
    {
        get
        {
            if (ScanResult is {} scan)
                return AnalyzerNumberFormat.FormatBytes(scan.FileLength);

            return AnalysisState switch
            {
                AnalysisRunState.Scanning => "Scanning...",
                AnalysisRunState.Canceled => "Scan canceled",
                AnalysisRunState.Failed => "Size unavailable",
                _ => "Select a file to view its size."
            };
        }
    }

    public string Status => AnalysisState switch
    {
        AnalysisRunState.Scanning => "Scanning...",
        AnalysisRunState.Parsing => "Parsing...",
        AnalysisRunState.Analyzing => "Analyzing...",
        AnalysisRunState.Refining => $"Showing a sample · analyzing all values · {RefineProgressText}",
        AnalysisRunState.Succeeded => "Complete",
        AnalysisRunState.Canceled => "Canceled",
        AnalysisRunState.Failed => "Failed",
        _ => "Ready"
    };

    public bool HasDetailedSummary => !string.IsNullOrWhiteSpace(DetailedSummary);
    public bool HasPreview => PreviewLines.Count > 0;
    public string PreviewCaption => $"first {PreviewLines.Count.ToString(CultureInfo.InvariantCulture)} lines";
    public string SelectedFileDetails => ScanResult is {} scan ? $"{scan.FilePath} · {AnalyzerNumberFormat.FormatBytes(scan.FileLength)}" : SelectedFileSize;
    public bool HasSuccessfulAnalysis => AnalysisState == AnalysisRunState.Succeeded;
    public bool IsBusy => IsScanning || IsAnalyzing;
    public bool IsScanning => AnalysisState == AnalysisRunState.Scanning;
    public bool IsAnalyzing => AnalysisState is AnalysisRunState.Parsing or AnalysisRunState.Analyzing or AnalysisRunState.Refining;
    public bool IsRefining => AnalysisState == AnalysisRunState.Refining;
    public string RefineProgressText => RefineProgress.ToInvariant("P0");

    /// <summary>Inputs with more values than this are first analyzed from a sample so results appear quickly.</summary>
    internal int SampleThreshold { get; set; } = AnalysisSampler.DefaultThreshold;

    /// <summary>The number of evenly spaced values in the quick sample.</summary>
    internal int SampleSize { get; set; } = AnalysisSampler.DefaultSampleSize;

    public StorageType? EffectiveStorageType => SelectedDataType == StorageType.None ? DetectedDataType : SelectedDataType;
    public string DetectedEncodingText => DetectedEncoding is {} encoding ? AnalyzerNumberFormat.FormatEncoding(encoding) : "Not detected";
    public string DetectedDataTypeText => DetectedDataType?.ToString() ?? "Not detected";
    public string EffectiveDataTypeText => EffectiveStorageType?.ToString() ?? "Not available";
    public string PhysicalLineCountText => PhysicalLineCount?.ToInvariant("N0") ?? "Not scanned";
    public string ValueCountText => ValueCount?.ToInvariant("N0") ?? "Not scanned";
    public bool SupportsSegments => EffectiveTypeMetadata?.SupportsSegments == true;
    public bool CanEditAnalysisSettings => HasSelectedFile && !IsBusy;
    public bool CanSelectDataType => !IsBusy;
    internal AnalyzerTypeMetadata? EffectiveTypeMetadata => EffectiveStorageType is {} storageType ? AnalyzerTypeMetadata.Get(storageType.ToTypeCode()) : null;

    /// <summary>A segment size from Settings that replaces the per-file recommendation; null uses the recommendation.</summary>
    internal int? FixedSegmentSize { get; set; }

    public void Dispose()
    {
        if (_disposed)
            return;

        _disposed = true;
        _operations.Dispose();
        AnalysisState = AnalysisRunState.Canceled;
        SelectFileCommand.Cancel();
        AnalyzeCommand.Cancel();
    }

    public async Task SelectFilePathAsync(string filePath, CancellationToken token = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(filePath);
        ObjectDisposedException.ThrowIf(_disposed, this);
        AnalyzeCommand.Cancel();
        CancellationTokenSource operation = _operations.Begin(token);

        try
        {
            await SelectFilePathCoreAsync(filePath, operation).ConfigureAwait(true);
        }
        finally
        {
            _operations.Complete(operation);
        }
    }

    internal void MarkAnalysisPending()
    {
        if (!HasSelectedFile)
            return;

        _operations.Invalidate();
        AnalyzeCommand.Cancel();
        HasPendingAnalysis = true;
        AnalysisState = AnalysisRunState.Ready;
    }

    private async Task SelectFilePathCoreAsync(string filePath, CancellationTokenSource operation)
    {
        CancellationToken token = operation.Token;
        token.ThrowIfCancellationRequested();
        PendingFilePath = filePath;
        ScanResult = null;
        PreviewLines = [];
        HasPendingAnalysis = false;
        DetailedSummary = string.Empty;
        SegmentSizeRecommendation = "Estimating segment size...";
        AnalysisState = AnalysisRunState.Scanning;

        try
        {
            FileScanResult scanResult = await _analysisService.ScanAsync(filePath, token).ConfigureAwait(true);

            if (!_operations.IsCurrent(operation))
                return;

            token.ThrowIfCancellationRequested();

            // Read the preview before the file becomes ready: starting an analysis cancels this operation.
            IReadOnlyList<string> preview = await _analysisService.ReadPreviewAsync(filePath, PreviewLineCount, token).ConfigureAwait(true);

            if (!_operations.IsCurrent(operation))
                return;

            token.ThrowIfCancellationRequested();

            // Configure defaults before publishing the descriptor: segment-size changes must not invalidate this scan.
            StorageType effectiveType = SelectedDataType == StorageType.None ? scanResult.DetectedStorageType : SelectedDataType;
            if (AnalyzerTypeMetadata.Get(effectiveType.ToTypeCode()).SupportsSegments)
                ApplyRecommendedSegmentSize(scanResult.ValueCount);
            else
                SegmentSizeRecommendation = "Segment analysis is not available for string input.";

            ScanResult = scanResult;
            HasPendingAnalysis = true;
            AnalysisState = AnalysisRunState.Ready;
            PreviewLines = preview.Select(static (line, index) => new FilePreviewLine((index + 1).ToString(CultureInfo.InvariantCulture), line)).ToArray();
        }
        catch (OperationCanceledException)
        {
            if (_operations.IsCurrent(operation))
            {
                SegmentSizeRecommendation = "Select a file to continue.";
                DetailedSummary = "File scan canceled.";
                AnalysisState = AnalysisRunState.Canceled;
            }

            throw;
        }
        catch (Exception ex)
        {
            if (_operations.IsCurrent(operation))
            {
                SegmentSizeRecommendation = "Correct the file and select it again.";
                DetailedSummary = ex.Message;
                AnalysisState = AnalysisRunState.Failed;
            }
        }
    }

    [RelayCommand(CanExecute = nameof(CanSelectFile))]
    private Task SelectFileAsync(CancellationToken token) => OpenFileAsync(null, token);

    // All UI requests end here. Direct callers of SelectFilePathAsync still observe cancellation.
    internal async Task OpenFileAsync(string? filePath, CancellationToken token = default)
    {
        try
        {
            filePath ??= await _fileSelectionPicker.PickFileAsync(token).ConfigureAwait(true);

            if (string.IsNullOrWhiteSpace(filePath))
                return;

            await SelectFilePathAsync(filePath, token).ConfigureAwait(true);
        }
        catch (OperationCanceledException)
        {
            // Canceling or superseding a scan is already reflected in the current selection.
        }
        catch (Exception ex)
        {
            DetailedSummary = ex.Message;
            AnalysisState = AnalysisRunState.Failed;
        }
    }

    [RelayCommand(CanExecute = nameof(CanAnalyze))]
    [SuppressMessage("Major Code Smell", "S1854:Unused assignments should be removed", Justification = "The raw input is hoisted into the async state machine, so clearing it lets the input be collected while the result is published.")]
    private async Task AnalyzeAsync(CancellationToken token)
    {
        if (!CanAnalyze())
            return;

        FileScanResult scanResult = ScanResult!;
        StorageType effectiveType = EffectiveStorageType!.Value;
        AnalysisSettings settings = new AnalysisSettings(effectiveType.ToTypeCode(), SegmentSize);
        CancellationTokenSource operation = _operations.Begin(token);
        Stopwatch stopwatch = Stopwatch.StartNew();

        try
        {
            token = operation.Token;
            DetailedSummary = string.Empty;
            AnalysisState = AnalysisRunState.Parsing;
            Array? values = await _analysisService.LoadAsync(scanResult, effectiveType, token).ConfigureAwait(true);
            if (IsStale())
                return;

            AnalysisState = AnalysisRunState.Analyzing;
            SegmentMergeConfig mergeConfig = _getMergeConfig();

            Array? sample = await AnalysisSampler.CreateSampleAsync(values, SampleThreshold, SampleSize, token).ConfigureAwait(true);
            if (IsStale())
                return;

            if (sample != null)
            {
                AnalysisResult sampled = await _analysisService.AnalyzeAsync(sample, settings.SegmentSize, mergeConfig, null, token).ConfigureAwait(true);
                if (IsStale())
                    return;

                await _applyReport(sampled with { SampledValueCount = sample.Length }, scanResult, token).ConfigureAwait(true);
                if (IsStale())
                    return;

                HasPendingAnalysis = false;
                RefineProgress = 0.0d;
                AnalysisState = AnalysisRunState.Refining;
            }

            // Progress<T> posts reports to the UI context captured here.
            Progress<double>? progress = sample == null
                ? null
                : new Progress<double>(value =>
                {
                    if (_operations.IsCurrent(operation) && AnalysisState == AnalysisRunState.Refining)
                        RefineProgress = value;
                });
            AnalysisResult analysis = await _analysisService.AnalyzeAsync(values, settings.SegmentSize, mergeConfig, progress, token).ConfigureAwait(true);

            // Release the raw input (which may contain duplicates) so it can be collected while the result is published.
            values = null;
            if (IsStale())
                return;

            await _applyReport(analysis, scanResult, token).ConfigureAwait(true);
            if (IsStale())
                return;

            LastAnalysisDuration = stopwatch.Elapsed;
            AnalysisState = AnalysisRunState.Succeeded;
            HasPendingAnalysis = false;
        }
        catch (OperationCanceledException)
        {
            if (!_operations.IsCurrent(operation))
                return;

            DetailedSummary = AnalysisState switch
            {
                AnalysisRunState.Parsing => "Parsing canceled.",
                AnalysisRunState.Refining => "Full analysis canceled; the sampled result is still shown.",
                _ => "Analysis canceled."
            };
            AnalysisState = AnalysisRunState.Canceled;
            HasPendingAnalysis = HasSelectedFile;
        }
        catch (Exception ex)
        {
            if (!_operations.IsCurrent(operation))
                return;

            DetailedSummary = ex.Message;
            AnalysisState = AnalysisRunState.Failed;
            HasPendingAnalysis = HasSelectedFile;
        }
        finally
        {
            _operations.Complete(operation);
        }

        // A canceled step throws; a superseded one stops quietly.
        bool IsStale()
        {
            token.ThrowIfCancellationRequested();
            return !_operations.IsCurrent(operation);
        }
    }

    [RelayCommand(CanExecute = nameof(CanCancelAnalyze))]
    private void CancelAnalyze()
    {
        _operations.Cancel();
        if (IsScanning)
            SelectFileCommand.Cancel();
        else
            AnalyzeCommand.Cancel();
    }

    partial void OnSelectedDataTypeChanged(StorageType value)
    {
        NotifyEffectiveDataTypeChanged();
        MarkAnalysisPending();
    }

    partial void OnSegmentSizeInputChanged(decimal? value)
    {
        // Segment size only matters for types with segments; the value is applied only when it is valid either way.
        ValidateIf(SupportsSegments, value, nameof(SegmentSizeInput));

        if (!AnalyzerInputValidation.TryValidateWholeNumber(value, SegmentAnalysisConfig.MinimumSegmentSize, SegmentPlanner.MaximumSegmentSize, "Segment size", out int segmentSize, out _))
            return;

        if (SegmentSize != segmentSize)
        {
            SegmentSize = segmentSize;
            OnPropertyChanged(nameof(SegmentSize));
            MarkAnalysisPending();
            if (ValueCount is {} count)
                UpdateSegmentSizeEstimate(count, segmentSize);
        }
    }

    private void OnErrorsChanged(object? sender, DataErrorsChangedEventArgs e) => AnalyzeCommand.NotifyCanExecuteChanged();

    partial void OnScanResultChanged(FileScanResult? value) => NotifyEffectiveDataTypeChanged();

    // The dialog has done its job once results start publishing; refinement continues in the background.
    partial void OnAnalysisStateChanged(AnalysisRunState value)
    {
        if (value is AnalysisRunState.Succeeded or AnalysisRunState.Refining)
            RequestClose();
    }

    private bool CanSelectFile() => !IsBusy;

    private bool CanAnalyze() => HasSelectedFile && HasPendingAnalysis && !_disposed && !IsBusy && !HasErrors && EffectiveStorageType != null;

    private bool CanCancelAnalyze() => IsBusy;

    private void NotifyEffectiveDataTypeChanged()
    {
        OnPropertyChanged(nameof(DetectedDataTypeText));
        OnPropertyChanged(nameof(EffectiveDataTypeText));
        OnPropertyChanged(nameof(EffectiveStorageType));
        OnPropertyChanged(nameof(EffectiveTypeMetadata));
        OnPropertyChanged(nameof(SupportsSegments));
        ValidateIf(SupportsSegments, SegmentSizeInput, nameof(SegmentSizeInput));
        AnalyzeCommand.NotifyCanExecuteChanged();
    }

    private void ApplyRecommendedSegmentSize(int valueCount)
    {
        int segmentSize = FixedSegmentSize ?? SegmentPlanner.Recommend(valueCount).SegmentSize;
        SegmentSizeInput = segmentSize;

        UpdateSegmentSizeEstimate(valueCount, segmentSize);
    }

    private void UpdateSegmentSizeEstimate(int valueCount, int segmentSize)
    {
        if (valueCount < SegmentAnalysisConfig.MinimumSegmentSize)
        {
            SegmentSizeRecommendation = $"Overall analysis is available; segment analysis requires at least {SegmentAnalysisConfig.MinimumSegmentSize.ToInvariant("N0")} unique values.";
            return;
        }

        int segmentCount = SegmentPlanner.GetSegmentCount(valueCount, segmentSize);
        SegmentSizeRecommendation = $"Estimated: {segmentCount.ToInvariant("N0")} segments. Actual results depend on the unique-value count.";
    }
}