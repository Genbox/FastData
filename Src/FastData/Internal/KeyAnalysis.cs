using System.Diagnostics.CodeAnalysis;
using Genbox.FastData.Config;

namespace Genbox.FastData.Internal;

// A state instance belongs to one owned input, immutable configuration and encoding.
// Candidate analysis is synchronized by the owner; hashes are published only when complete.
internal abstract class KeyAnalysis<TKey>
{
    private readonly Dictionary<HashAnalysis, HashData> _layouts = new Dictionary<HashAnalysis, HashData>();
    internal ReadOnlyMemory<TKey>? Keys { get; set; }

    [SuppressMessage("Correctness", "SS004:Implement Equals() and GetHashcode() methods for a type used in a collection.", Justification = "Shared HashAnalysis instances identify cached layouts by reference, not by value.")]
    internal HashData GetHashData(HashAnalysis hash, DataConfig config, CancellationToken token)
    {
        if (!_layouts.TryGetValue(hash, out HashData? data))
        {
            data = HashData.FromHashCodes(hash.HashCodes,
                config.StructureSettings.HashTableCapacityFactor,
                config.StructureSettings.OptimizeHashTableBucketSize,
                config.StructureSettings.RoundModuloToPowerOfTwo,
                config.StructureSettings.RoundModuloToPowerOfTwoThreshold, token);

            _layouts.Add(hash, data);
        }

        return data;
    }
}