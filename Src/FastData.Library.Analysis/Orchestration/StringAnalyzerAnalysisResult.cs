using Genbox.FastData.Library.Analysis.Abstracts;
using Genbox.FastData.Library.Analysis.Analysis.Reports;
using Genbox.FastData.Library.Analysis.Data;

namespace Genbox.FastData.Library.Analysis.Orchestration;

public sealed class StringAnalyzerAnalysisResult(PreparedDataset<string> dataset, StringAnalysisReport overallAnalysis) : AnalyzerAnalysisResult<string>(dataset)
{
    public StringAnalysisReport OverallAnalysis { get; } = overallAnalysis;
}