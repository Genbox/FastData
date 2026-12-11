using System.Runtime.InteropServices;

namespace Genbox.FastData.Analyzer.UI.Features.Distribution;

/// <param name="RequestedBucketCount">The manual bucket count, or null for automatic selection.</param>
[StructLayout(LayoutKind.Auto)]
internal readonly record struct DistributionBucketCountSelection(int? RequestedBucketCount, int EffectiveBucketCount);