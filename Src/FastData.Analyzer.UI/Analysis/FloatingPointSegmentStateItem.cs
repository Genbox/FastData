using System.Runtime.InteropServices;
using Genbox.FastData.Library.Analysis.Enums;

namespace Genbox.FastData.Analyzer.UI.Analysis;

[StructLayout(LayoutKind.Auto)]
internal readonly record struct FloatingPointSegmentStateItem(int SegmentIndex, int StartIndex, int EndIndex, double MinimumValue, double MaximumValue, ModelType ModelType, double Confidence);