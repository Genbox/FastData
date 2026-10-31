using Genbox.FastData.Library.Analysis.Data;
using Genbox.FastData.Library.Analysis.Metadata;
using Genbox.FastData.Library.Import;
using Genbox.FastData.Library.Import.Enums;

namespace Genbox.FastData.Library.Analysis.Abstracts;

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