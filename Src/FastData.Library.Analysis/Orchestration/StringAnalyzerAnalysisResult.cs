using Genbox.FastData.Library.Analysis.Abstracts;
using Genbox.FastData.Library.Analysis.Data;
using Genbox.FastData.Library.Analysis.Reports;

namespace Genbox.FastData.Library.Analysis.Orchestration;

public sealed class StringAnalyzerAnalysisResult(PreparedDataset<string> dataset, StringAnalysisReport overallAnalysis) : AnalyzerAnalysisResult<string>(dataset)
{
    public StringAnalysisReport OverallAnalysis { get; } = overallAnalysis;
}