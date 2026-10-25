using Genbox.FastData.Analyzer.Data;
using Genbox.FastData.Analyzer.Metadata;
using Genbox.FastData.Data.Import;
using Genbox.FastData.Data.Import.Enums;

namespace Genbox.FastData.Analyzer.Abstracts;

public abstract class AnalyzerAnalysisResult(StorageType storageType)
{
    public StorageType StorageType { get; } = storageType;
    public AnalyzerTypeMetadata Type { get; } = AnalyzerTypeMetadata.Get(storageType);
    public AnalyzerValueCategory Category => Type.Category;

    public abstract IPreparedDataset Dataset { get; }
}

public abstract class AnalyzerAnalysisResult<T>(PreparedDataset<T> dataset) : AnalyzerAnalysisResult(StorageTypes.Of<T>())
{
    public override PreparedDataset<T> Dataset { get; } = dataset;
}