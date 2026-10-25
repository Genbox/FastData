using Genbox.FastData.Analyzer.Analysis.Enums;

namespace Genbox.FastData.Analyzer.Shared;

public sealed record CompositeModelDataSet(ulong[] Values, ModelType[] SegmentModelTypes, ModelType[] MergedModelTypes);