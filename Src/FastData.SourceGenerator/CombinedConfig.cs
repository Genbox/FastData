using System.Security.Cryptography;

namespace Genbox.FastData.SourceGenerator;

internal sealed class CombinedConfig(GenerationRequest request) : IEquatable<CombinedConfig>
{
    public GenerationRequest Request { get; } = request;
    internal string IncrementalKey { get; } = GetIncrementalKey(request);

    public bool Equals(CombinedConfig? other) => other != null && string.Equals(IncrementalKey, other.IncrementalKey, StringComparison.Ordinal);

    public override bool Equals(object? obj) => obj is CombinedConfig other && Equals(other);
    public override int GetHashCode() => StringComparer.Ordinal.GetHashCode(IncrementalKey);

    private static string GetIncrementalKey(GenerationRequest request)
    {
        using SHA256 hash = SHA256.Create();
        using (CryptoStream digest = new CryptoStream(Stream.Null, hash, CryptoStreamMode.Write))
        using (BufferedStream output = new BufferedStream(digest))
            request.Write(output);

        return BitConverter.ToString(hash.Hash!).Replace("-", "");
    }
}