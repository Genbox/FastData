using Genbox.FastData.Analyzer.Abstracts;
using Genbox.FastData.Analyzer.Analysis.Reports;
using Genbox.FastData.Analyzer.Data;

namespace Genbox.FastData.Analyzer.Orchestration;

public sealed class StringAnalyzerAnalysisResult(PreparedDataset<string> dataset, StringAnalysisReport overallAnalysis) : AnalyzerAnalysisResult<string>(dataset)
{
    public StringAnalysisReport OverallAnalysis { get; } = overallAnalysis;
}