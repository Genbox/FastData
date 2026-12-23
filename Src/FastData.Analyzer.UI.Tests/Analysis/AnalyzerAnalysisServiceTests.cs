using System.Globalization;
using Genbox.FastData.Analyzer.UI.Analysis;
using Genbox.FastData.Analyzer.UI.Features.Distribution;
using Genbox.FastData.Analyzer.UI.Features.Summary;
using Genbox.FastData.Analyzer.UI.Presentation.Charts;
using Genbox.FastData.Analyzer.UI.Presentation.Statistics;
using Genbox.FastData.Analyzer.UI.Tests.Code;
using Genbox.FastData.Library.Analysis.Metadata;
using Genbox.FastData.Library.Analysis.Modeling;
using Genbox.FastData.Library.Analysis.Orchestration;
using Genbox.FastData.Library.Import.Enums;
using Genbox.FastData.Library.Import.Models;

namespace Genbox.FastData.Analyzer.UI.Tests.Analysis;

/// <summary>Covers what the UI projects from an analysis; the analysis itself is covered by FastData.Library.Analysis.Tests.</summary>
public class AnalyzerAnalysisServiceTests
{
    public static TheoryData<StorageType, Type> ConcreteTypeCases => new TheoryData<StorageType, Type>
    {
        { StorageType.SByte, typeof(sbyte[]) },
        { StorageType.Byte, typeof(byte[]) },
        { StorageType.Int16, typeof(short[]) },
        { StorageType.UInt16, typeof(ushort[]) },
        { StorageType.Int32, typeof(int[]) },
        { StorageType.UInt32, typeof(uint[]) },
        { StorageType.Int64, typeof(long[]) },
        { StorageType.UInt64, typeof(ulong[]) },
        { StorageType.Single, typeof(float[]) },
        { StorageType.Double, typeof(double[]) },
        { StorageType.String, typeof(string[]) }
    };

    [Theory]
    [InlineData(TypeCode.Single)]
    [InlineData(TypeCode.Double)]
    public async Task AnalyzeAsync_FloatingPointValuesWithDuplicates_SummarizesDeduplicatedValues(TypeCode dataType)
    {
        // -0.0 and 0.0 are one value; the continuous distribution spans the deduplicated endpoints.
        Array values = dataType == TypeCode.Single
            ? new[] { 10.0f, -0.0f, 0.0f, 2.5f, -10.0f, 10.0f }
            : new[] { 10.0d, -0.0d, 0.0d, 2.5d, -10.0d, 10.0d };

        AnalyzerFileAnalysisService service = new AnalyzerFileAnalysisService();

        AnalysisResult result = await service.AnalyzeAsync(values, 4096, null, TestContext.Current.CancellationToken);
        DistributionDisplayData distribution = result.CreateDistribution(new DistributionDisplayOptions(4));

        Assert.NotNull(result.FloatingPointSegments);
        Assert.Equal(4, result.UniqueCount);
        Assert.Equal("4", FindHighlight(result.Summary, "Unique").Value);
        Assert.Equal("2", FindHighlight(result.Summary, "Duplicates").Value);
        Assert.Equal("0.625", FindHighlight(result.Summary, "Average").Value);
        Assert.Equal("Median 1.25", FindHighlight(result.Summary, "Average").Detail);
        Assert.Equal(4, distribution.Buckets.Count);
        Assert.Equal(4, distribution.Buckets.Sum(static bucket => bucket.CountValue));
        Assert.Equal("-10 - -5", distribution.Buckets[0].Range);
        Assert.Equal("5 - 10", distribution.Buckets[^1].Range);
    }

    [Fact]
    public async Task AnalyzeAsync_IntegerValuesWithDuplicates_SummarizesUniqueValues()
    {
        int[] values = [10, 0, 10, 2, 10];
        AnalyzerFileAnalysisService service = new AnalyzerFileAnalysisService();

        AnalysisResult result = await service.AnalyzeAsync(values, 4096, null, TestContext.Current.CancellationToken);

        IntegerAnalyzerAnalysisResult<int> source = Assert.IsType<IntegerAnalyzerAnalysisResult<int>>(result.Source);
        Assert.Equal(3, result.UniqueCount);
        Assert.Equal("1", result.Bits!.LowByteHeatmap[10].Count);
        Assert.Equal("4.00", FindHighlight(result.Summary, "Average").Value);
        Assert.Equal("Median 2.00", FindHighlight(result.Summary, "Average").Detail);
        SummaryStatGroupViewModel gaps = Assert.Single(result.Summary.StatGroups, static group => group.Name == "Gaps");
        Assert.Equal("2", Assert.Single(gaps.Stats, static stat => stat.Name == "Count").Value);

        SummaryStatGroupViewModel model = Assert.Single(result.Summary.StatGroups, static group => group.Name == "Model");
        string helpText = Assert.IsType<string>(Assert.Single(model.Stats, static stat => stat.Name == "Selected model").HelpText);

        foreach (ModelFit candidate in source.OverallAnalysis.Models.Candidates)
        {
            string confidenceText = $"{AnalyzerChartFactory.FormatModelType(candidate.Type)}: {candidate.RecognitionScore.ToString("P2", CultureInfo.InvariantCulture)}";
            Assert.Contains(confidenceText, helpText, StringComparison.Ordinal);
        }

        DistributionDisplayData distribution = result.CreateDistribution(new DistributionDisplayOptions(3));
        Assert.Equal([2, 0, 1], distribution.Buckets.Select(static bucket => bucket.CountValue));
    }

    [Theory]
    [MemberData(nameof(ConcreteTypeCases))]
    public async Task LoadAndAnalyzeAsync_EveryConcreteType_DispatchesToMatchingAnalyzer(StorageType dataType, Type arrayType)
    {
        using TempFile file = TempFile.Create("1\n2\n");
        AnalyzerFileAnalysisService service = new AnalyzerFileAnalysisService();

        FileScanResult scanResult = await service.ScanAsync(file.FilePath, TestContext.Current.CancellationToken);
        Array values = await service.LoadAsync(scanResult, dataType, TestContext.Current.CancellationToken);
        AnalysisResult result = await service.AnalyzeAsync(values, 4096, null, TestContext.Current.CancellationToken);

        Assert.IsType(arrayType, values);
        Assert.Equal(dataType.ToTypeCode(), result.DataType);
        Assert.Equal(new AnalysisSettings(dataType.ToTypeCode(), 4096), result.Settings);
        Assert.Equal(AnalyzerTypeMetadata.Get(dataType.ToTypeCode()).Category, result.ValueCategory);
        Assert.IsType(arrayType, result.Dataset.UniqueValues);
        Assert.Equal(AnalyzerTypeMetadata.Get(dataType.ToTypeCode()).SupportsBits, result.Bits != null);
    }

    [Fact]
    public async Task AnalyzeAsync_StringValuesWithDuplicates_DistributesDeduplicatedUtf8Lengths()
    {
        string[] values = ["beta", "alpha", "gamma", "beta", "alpha", "delta", "beta"];
        AnalyzerFileAnalysisService service = new AnalyzerFileAnalysisService();

        AnalysisResult result = await service.AnalyzeAsync(values, 4096, null, TestContext.Current.CancellationToken);
        DistributionDisplayData distribution = result.CreateDistribution(new DistributionDisplayOptions(null));

        Assert.IsType<StringAnalyzerAnalysisResult>(result.Source);
        Assert.Equal("4", FindHighlight(result.Summary, "Unique").Value);
        Assert.Equal("3", FindHighlight(result.Summary, "Duplicates").Value);
        Assert.DoesNotContain(result.Summary.StatGroups, static group => group.Name == "Top values");
        Assert.Equal([1, 3], distribution.Buckets.Select(static bucket => bucket.CountValue));
        Assert.Equal("UTF-8 length distribution", distribution.Title);
        Assert.Equal("UTF-8 bytes", result.Summary.ChartValueLabel);
        Assert.Contains("deduplicated keys", distribution.Subtitle, StringComparison.Ordinal);
    }

    private static SummaryCardViewModel FindHighlight(SummaryTabData summary, string name) => Assert.Single(summary.Cards, stat => stat.Name == name);
}