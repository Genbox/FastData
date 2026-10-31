using Genbox.FastData.Library.Analysis.Data;
using Genbox.FastData.Library.Analysis.Metadata;

namespace Genbox.FastData.Library.Analysis.Abstracts;

public abstract class AnalyzerAnalysisResult(TypeCode typeCode)
{
    public TypeCode TypeCode { get; } = typeCode;
    public AnalyzerTypeMetadata Type { get; } = AnalyzerTypeMetadata.Get(typeCode);
    public AnalyzerValueCategory Category => Type.Category;

    public abstract IPreparedDataset Dataset { get; }
}

public abstract class AnalyzerAnalysisResult<T>(PreparedDataset<T> dataset) : AnalyzerAnalysisResult(System.Type.GetTypeCode(typeof(T)))
{
    public override PreparedDataset<T> Dataset { get; } = dataset;
}