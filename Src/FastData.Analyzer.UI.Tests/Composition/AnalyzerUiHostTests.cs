using Genbox.FastData.Library.Analysis.Orchestration;
using Genbox.FastData.Library.Analysis.Segments;
using Genbox.FastData.Analyzer.UI.Analysis;
using Genbox.FastData.Analyzer.UI.Composition;
using Genbox.FastData.Analyzer.UI.Settings;
using Genbox.FastData.Analyzer.UI.Shell;
using Genbox.FastData.Analyzer.UI.Tests.Code;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;

namespace Genbox.FastData.Analyzer.UI.Tests.Composition;

public class AnalyzerUiHostTests
{
    [Fact]
    public async Task ConfiguredDefaults_InitializeMainWindowChildViewModels()
    {
        using IHost host = AnalyzerUiHost.Build(CreateConfiguration(("SegmentAnalysis:SegmentSize", "768"),
            ("SegmentMerge:MergeThreshold", "0.42"),
            ("UserInterface:DefaultDistributionBucketCount", "23")));
        await host.StartAsync(TestContext.Current.CancellationToken);

        try
        {
            IServiceProvider services = host.Services;
            using MainWindowViewModel viewModel = ViewModels.CreateMain(null,
                services.GetRequiredService<AnalyzerFileAnalysisService>(),
                segmentAnalysisConfig: services.GetRequiredService<IOptions<SegmentAnalysisConfig>>().Value,
                segmentMergeConfig: services.GetRequiredService<IOptions<SegmentMergeConfig>>().Value,
                uiOptions: services.GetRequiredService<IOptions<AnalyzerUiOptions>>().Value);

            Assert.Equal(768, viewModel.AnalyzeFile.SegmentSize);
            Assert.Equal(0.42d, viewModel.SegmentsTab.MergeThreshold);
            Assert.Equal(23, viewModel.DistributionTab.BucketCount);
        }
        finally
        {
            await host.StopAsync(TestContext.Current.CancellationToken);
        }
    }

    private static IConfiguration CreateConfiguration(params (string Key, string Value)[] overrides)
    {
        Dictionary<string, string?> values = new Dictionary<string, string?>(StringComparer.OrdinalIgnoreCase)
        {
            ["AnalyzerAnalysis:PeakMemoryBudgetBytes"] = "123456789",
            ["SegmentAnalysis:SegmentSize"] = "1024",
            ["SegmentAnalysis:MaxDegreeOfParallelism"] = "4",
            ["SegmentAnalysis:MinValuesForParallelAnalysis"] = "2048",
            ["SegmentMerge:MergeThreshold"] = "0.625",
            ["SegmentMerge:AbsorbIsolatedSegments"] = "false",
            ["SegmentMerge:RecognitionScoreSimilarityWeight"] = "0.30",
            ["SegmentMerge:FitSimilarityWeight"] = "0.15",
            ["SegmentMerge:GapSimilarityWeight"] = "0.15",
            ["SegmentMerge:DensitySimilarityWeight"] = "0.10",
            ["SegmentMerge:EntropySimilarityWeight"] = "0.15",
            ["SegmentMerge:BoundarySimilarityWeight"] = "0.15",
            ["BenchmarkExecution:TimeoutSeconds"] = "45",
            ["UserInterface:DefaultDistributionBucketCount"] = "37",
            ["UserInterface:DistributionRefreshDebounceMilliseconds"] = "25"
        };

        foreach ((string key, string value) in overrides)
            values[key] = value;

        return new ConfigurationBuilder().AddInMemoryCollection(values).Build();
    }
}