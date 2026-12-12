using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using Avalonia.Controls;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Genbox.FastData.Library.Benchmarking;
using Genbox.FastData.Analyzer.UI.Analysis;
using Genbox.FastData.Analyzer.UI.Benchmarking;
using Genbox.FastData.Analyzer.UI.Features.AnalyzeFile;
using Genbox.FastData.Analyzer.UI.Features.Recommendations;
using Genbox.FastData.Analyzer.UI.Shell;
using Genbox.FastData.Analyzer.UI.Tests.Code;
using Genbox.FastData.Library.Import.Enums;
using static Genbox.FastData.Analyzer.UI.Tests.Code.HeadlessSessionFixture;

namespace Genbox.FastData.Analyzer.UI.Tests.Shell;

/// <summary>Representative desktop flows; structure and workload coverage belongs to service and generator tests.</summary>
[Collection(HeadlessCollection.Name)]
public sealed class TestDataEndToEndTests(HeadlessSessionFixture fixture)
{
    public static IEnumerable<object[]> Files()
    {
        string? configuredRoot = Environment.GetEnvironmentVariable("FASTDATA_TESTDATA_ROOT");
        DirectoryInfo? directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory != null && !Directory.Exists(Path.Combine(directory.FullName, "TestData")))
            directory = directory.Parent;
        string root = configuredRoot ?? Path.Combine(directory?.FullName ?? throw new InvalidOperationException("TestData directory not found. Set FASTDATA_TESTDATA_ROOT when using an external build output."), "TestData");
        return new[] { "Integers/sparse.txt", "FloatingPoint/mixed.txt", "Strings/unicode.txt" }.Select(name => new object[] { Path.Combine(root, name) });
    }

    [SuppressMessage("Usage", "VSTHRD003:Avoid awaiting foreign Tasks", Justification = "The test starts planning and source loading on this UI context.")]
    [SuppressMessage("Correctness", "IDISP001:Dispose created", Justification = "GeneratedCodeWindow owns and disposes the code view model when closed.")]
    [Theory]
    [MemberData(nameof(Files))]
    public Task File_AnalysisWindowsAndCompiledBenchmarkAgreeWithInput(string path) => fixture.RunAsync(async () =>
    {
        await using BenchmarkExecutionQueue queue = new BenchmarkExecutionQueue();
        using BenchmarkService service = new BenchmarkService(queue);
        using MainWindowViewModel model = ViewModels.CreateMain(benchmarkService: service);
        model.RecommendationsTab.SampleCount = 2;
        MainWindow main = new MainWindow { DataContext = model, Width = 1280, Height = 900 };
        AnalyzeFileWindow import = new AnalyzeFileWindow { DataContext = model.AnalyzeFile };

        try
        {
            ShowFocused(main);
            ShowFocused(import);
            await model.AnalyzeFile.SelectFilePathAsync(path, TestContext.Current.CancellationToken);
            StorageType type = Assert.IsType<StorageType>(model.AnalyzeFile.DetectedDataType);
            (int count, HashSet<object> keys) = ReadOracle(path, type);
            Assert.Equal(count, model.AnalyzeFile.ValueCount);
            import.UpdateLayout();
            Assert.Contains(import.GetVisualDescendants().OfType<TextBlock>(), block => block.Text == model.AnalyzeFile.ValueCountText);
            await model.AnalyzeFile.AnalyzeCommand.ExecuteAsync(null);
            await model.RecommendationsTab.PlanningTask;
            Assert.True(model.AnalyzeFile.HasSuccessfulAnalysis, model.AnalyzeFile.DetailedSummary);
            Assert.Equal(type.ToTypeCode(), model.PublishedAnalysis!.DataType);
            import.Close();
            ShowFocused(main);
            TabControl navigation = main.GetVisualDescendants().OfType<TabControl>().Single();

            for (int tab = 0; tab < 5; tab++)
            {
                if ((tab == 1 && !model.IsSegmentsTabVisible) || (tab == 3 && !model.IsBitsTabVisible))
                    continue;
                navigation.SelectedIndex = tab;
                main.UpdateLayout();
                Dispatcher.UIThread.RunJobs();
                Assert.Equal(tab, navigation.SelectedIndex);
            }

            RecommendationRowViewModel selected = Assert.Single(model.RecommendationsTab.Recommendations, row => row.IsDefault);
            model.RecommendationsTab.SelectedWorkload = Assert.Single(RecommendationsTabViewModel.WorkloadOptions, option => option.Kind == BenchmarkWorkloadKind.Existing);
            await model.RecommendationsTab.BenchmarkRecommendationAsync(selected, TestContext.Current.CancellationToken);
            BenchmarkResult result = Assert.IsType<BenchmarkResult>(selected.BenchmarkResult);
            Assert.True(result.IsAvailable, result.UnavailableReason);
            Assert.Equal(keys.Count, result.Execution!.QueryCount);
            Assert.Equal(keys.Count, result.Execution.ActualFoundCount);
            Assert.True(selected.MeasurementDetails.HasTiming);
            GeneratedCodeViewModel code = new GeneratedCodeViewModel(selected.RequestedStructure,
                async (language, token) => await service.GetSourceAsync(new BenchmarkDataset(type.ToTypeCode(), ToArray(keys, type)), selected.RequestedStructure, language, token).ConfigureAwait(true));
            GeneratedCodeWindow source = new GeneratedCodeWindow { DataContext = code };

            try
            {
                ShowFocused(source);
                await code.LoadingTask;
                Assert.Contains("FastDataLookup", code.Source, StringComparison.Ordinal);
            }
            finally { source.Close(); }
        }
        finally
        {
            import.Close();
            main.Close();
        }
    });

    private static Array ToArray(HashSet<object> keys, StorageType type)
    {
        Array values = Array.CreateInstance(Type.GetType($"System.{type}", true)!, keys.Count);
        int index = 0;
        foreach (object key in keys) values.SetValue(key, index++);
        return values;
    }

    private static (int Count, HashSet<object> Keys) ReadOracle(string path, StorageType type)
    {
        HashSet<object> keys = new HashSet<object>();
        int count = 0;
        using StreamReader reader = new StreamReader(path, true);

        while (reader.ReadLine() is {} line)
        {
            if (line.Length == 0 || line.StartsWith('#'))
                continue;
            object key = type == StorageType.String ? line : Convert.ChangeType(line, Type.GetType($"System.{type}", true)!, CultureInfo.InvariantCulture);
            keys.Add(key);
            count++;
        }

        return (count, keys);
    }
}