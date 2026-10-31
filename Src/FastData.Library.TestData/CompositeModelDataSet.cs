using Genbox.FastData.Library.Analysis.Analysis.Enums;

namespace Genbox.FastData.Library.TestData;

public sealed record CompositeModelDataSet(ulong[] Values, ModelType[] SegmentModelTypes, ModelType[] MergedModelTypes);