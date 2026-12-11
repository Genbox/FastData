using System.Diagnostics.CodeAnalysis;
using Genbox.FastData.Analyzer.UI.Features.Distribution;
using Genbox.FastData.Analyzer.UI.Presentation.Statistics;
using Genbox.FastData.Analyzer.UI.Shell;
using Genbox.FastData.Analyzer.UI.Tests.Code;

namespace Genbox.FastData.Analyzer.UI.Tests.Features.Distribution;

public class DistributionTabTests
{
    [Fact]
    [SuppressMessage("Usage", "VSTHRD003:Avoid awaiting foreign Tasks", Justification = "The test starts the refresh on this context and awaits its completion.")]
    public async Task AutomaticBucketCount_ShowsCalculatedCountAndLatestManualRefresh()
    {
        using TempFile file = TempFile.Create(Enumerable.Range(0, 8));
        using MainWindowViewModel viewModel = ViewModels.CreateMain();
        DistributionTabViewModel distributionTab = viewModel.DistributionTab;
        await viewModel.AnalyzeFile.SelectFilePathAsync(file.FilePath, TestContext.Current.CancellationToken);
        await viewModel.AnalyzeFile.AnalyzeCommand.ExecuteAsync(null);

        Assert.True(distributionTab.UseAutomaticBucketCount);
        Assert.Equal(4, distributionTab.BucketCount);
        Assert.Equal(4m, distributionTab.BucketCountInput);

        // The count is picked automatically, so the disabled field is not in error until the user takes over.
        distributionTab.BucketCountInput = null;
        Assert.Empty(distributionTab.GetErrors(nameof(DistributionTabViewModel.BucketCountInput)));
        distributionTab.UseAutomaticBucketCount = false;
        Assert.NotEmpty(distributionTab.GetErrors(nameof(DistributionTabViewModel.BucketCountInput)));
        Assert.True(distributionTab.HasErrors);
        distributionTab.UseAutomaticBucketCount = true;

        Assert.True(distributionTab.IsRefreshingDistribution);
        await distributionTab.RefreshTask;
        Assert.Equal(4m, distributionTab.BucketCountInput);
        Assert.Empty(distributionTab.GetErrors(nameof(DistributionTabViewModel.BucketCountInput)));

        distributionTab.UseAutomaticBucketCount = false;
        distributionTab.BucketCountInput = 3m;
        distributionTab.BucketCountInput = 5m;

        Assert.True(distributionTab.IsRefreshingDistribution);
        await distributionTab.RefreshTask;

        SummaryStatViewModel bucketStat = Assert.Single(distributionTab.Display.Stats, static stat => stat.Name == "Buckets");
        Assert.Equal(5, distributionTab.BucketCount);
        Assert.Equal(5m, distributionTab.BucketCountInput);
        Assert.Equal("5", bucketStat.Value);
    }

    [Fact]
    public async Task SelectBucket_StartsAtThePeakAndFollowsChartClicks()
    {
        using TempFile file = TempFile.Create(Enumerable.Range(0, 300).Select(static value => value * value));
        using MainWindowViewModel viewModel = ViewModels.CreateMain();
        await viewModel.AnalyzeFile.SelectFilePathAsync(file.FilePath, TestContext.Current.CancellationToken);
        await viewModel.AnalyzeFile.AnalyzeCommand.ExecuteAsync(null);
        DistributionTabViewModel distribution = viewModel.DistributionTab;

        Assert.Equal(1, distribution.SelectedBucket!.Bucket);

        distribution.SelectBucketCommand.Execute(2);
        Assert.Equal(3, distribution.SelectedBucket.Bucket);
    }
}