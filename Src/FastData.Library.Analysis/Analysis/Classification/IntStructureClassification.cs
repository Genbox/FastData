using System.Runtime.InteropServices;
using Genbox.FastData.Library.Analysis.Analysis.Enums;

namespace Genbox.FastData.Library.Analysis.Analysis.Classification;

[StructLayout(LayoutKind.Auto)]
public readonly record struct IntStructureClassification(SpatialSpreadType SpatialSpread, GapPatternType GapPattern, RangeStructureType RangeStructure, BitStructureType BitStructure);