using Avalonia;
using Genbox.FastData.Library.Benchmarking;
using Genbox.FastData.Library.Analysis.Orchestration;
using Genbox.FastData.Library.Analysis.Segments;
using Genbox.FastData.Analyzer.UI.Analysis;
using Genbox.FastData.Analyzer.UI.Benchmarking;
using Genbox.FastData.Analyzer.UI.Features.AnalyzeFile;
using Genbox.FastData.Analyzer.UI.Settings;
using Genbox.FastData.Analyzer.UI.Shell;
using Genbox.FastData.Library.Import.Models;
using Genbox.FastData.Enums;

namespace Genbox.FastData.Analyzer.UI.Tests.Code;

internal static class ViewModels
{
    internal static IFileSelectionPicker Picker { get; } = new EmptyPicker();

    internal static MainWindowViewModel CreateMain(IFileSelectionPicker? fileSelectionPicker = null,
                                                   AnalyzerFileAnalysisService? analysisService = null, IAnalyzerWindowService? windowService = null,
                                                   AppPreferencesService? themeService = null, IBenchmarkService? benchmarkService = null,
                                                   SegmentAnalysisConfig? segmentAnalysisConfig = null, SegmentMergeConfig? segmentMergeConfig = null,
                                                   AnalyzerUiOptions? uiOptions = null, int benchmarkTimeoutSeconds = BenchmarkRunSettings.DefaultTimeoutSeconds) =>
        new MainWindowViewModel(fileSelectionPicker ?? Picker, analysisService ?? new AnalyzerFileAnalysisService(),
            windowService ?? new RecordingWindowService(), themeService ?? new AppPreferencesService(new Application(), new RecordingSettingsStore()),
            benchmarkService ?? new UnavailableBenchmarks(), segmentAnalysisConfig ?? new SegmentAnalysisConfig(),
            segmentMergeConfig ?? new SegmentMergeConfig(), uiOptions ?? new AnalyzerUiOptions(), benchmarkTimeoutSeconds);

    internal static AnalyzeFileViewModel Analyze(IFileSelectionPicker? picker, AnalyzerFileAnalysisService service,
                                                 SegmentAnalysisConfig config, Func<AnalysisResult, FileScanResult, CancellationToken, Task> apply) =>
        new AnalyzeFileViewModel(picker ?? Picker, service, config, apply);

    private sealed class EmptyPicker : IFileSelectionPicker
    {
        public Task<string?> PickFileAsync(CancellationToken token = default) => Task.FromResult<string?>(null);
    }

    private sealed class UnavailableBenchmarks : IBenchmarkService
    {
        public Task<BenchmarkPlanResult> PlanAsync(BenchmarkDataset dataset, StructureType structure, CancellationToken token = default) =>
            Task.FromResult(BenchmarkPlanResult.Inapplicable(structure, "No benchmark configured for this test."));

        public Task<BenchmarkResult> BenchmarkAsync(BenchmarkDataset dataset, StructureType structure, BenchmarkWorkloadSpec workload, BenchmarkRunSettings settings, CancellationToken token = default) => throw new NotSupportedException();
        public Task<GeneratedFastDataSource> GetSourceAsync(BenchmarkDataset dataset, StructureType structure, GeneratedLanguage language, CancellationToken token = default) => throw new NotSupportedException();
    }
}