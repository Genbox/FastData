using System.Runtime.InteropServices;
using Genbox.FastData.Analyzer.Analysis.Enums;

namespace Genbox.FastData.Analyzer.Analysis.Classification;

[StructLayout(LayoutKind.Auto)]
public readonly record struct IntStructureClassification(SpatialSpreadType SpatialSpread, GapPatternType GapPattern, RangeStructureType RangeStructure, BitStructureType BitStructure);