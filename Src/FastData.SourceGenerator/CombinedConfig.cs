namespace Genbox.FastData.SourceGenerator;

internal sealed class CombinedConfig(GenerationRequest request, string incrementalKey) : IEquatable<CombinedConfig>
{
    public GenerationRequest Request { get; } = request;
    private string IncrementalKey { get; } = incrementalKey;

    public bool Equals(CombinedConfig? other) => other != null && string.Equals(IncrementalKey, other.IncrementalKey, StringComparison.Ordinal);
    public override bool Equals(object? obj) => obj is CombinedConfig other && Equals(other);
    public override int GetHashCode() => StringComparer.Ordinal.GetHashCode(IncrementalKey);
}