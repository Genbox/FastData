using System.Collections;
using System.Collections.ObjectModel;
using Genbox.FastData.Config;
using Genbox.FastData.Enums;
using Genbox.FastData.Generators;
using Genbox.FastData.Generators.Abstracts;
using Genbox.FastData.Internal;

namespace Genbox.FastData;

/// <summary>Read-only analysis of an owned key set, with internal state reusable by analysis and generation.</summary>
public abstract class GenerationInfo
{
    private protected GenerationInfo() {}

    /// <summary>Gets the selected structure.</summary>
    public StructureType Structure { get; internal init; }

    /// <summary>Gets the number of unique keys.</summary>
    public uint ItemCount { get; internal init; }

    /// <summary>Gets the string encoding used during analysis, or null for numeric keys.</summary>
    public GeneratorEncoding? Encoding { get; internal init; }

    /// <summary>Gets the selected hash, or null for structures without hashing.</summary>
    public HashFunctionMetadata? HashFunction { get; internal init; }

    /// <summary>Gets the ordered early exits and their expression costs.</summary>
    public IReadOnlyList<EarlyExitInfo> EarlyExits { get; internal init; } = Array.Empty<EarlyExitInfo>();

    /// <summary>Gets capabilities supported by the selected structure.</summary>
    public StructureCapability SupportedFeatures { get; internal init; }

    /// <summary>Gets the capabilities requested for the generated lookup.</summary>
    public StructureCapability RequiredFeatures { get; internal init; }

    /// <summary>Gets whether membership may return false positives.</summary>
    public bool IsApproximate => Structure == StructureType.BloomFilter;

    /// <summary>Gets logical generated-data estimates, excluding managed headers, alignment and generated code.</summary>
    public GenerationMemoryInfo MemoryUsage { get; internal init; } = null!;

    /// <summary>Gets structure dimensions such as word and entry counts.</summary>
    public IReadOnlyDictionary<string, long> Dimensions { get; internal init; } = new ReadOnlyDictionary<string, long>(new Dictionary<string, long>(StringComparer.Ordinal));

    internal Func<StructureType, CancellationToken, GenerationInfo> AnalyzeCandidate { get; init; } = null!;
    internal Func<ICodeGenerator, CancellationToken, string> Render { get; init; } = null!;
}

/// <summary>Analysis of a key set whose storage is owned by FastData.</summary>
public sealed class GenerationInfo<TKey> : GenerationInfo
{
    internal GenerationInfo(ReadOnlyMemory<TKey> keys)
    {
        Keys = new KeyCollection(keys);
    }

    internal KeyAnalysis<TKey> Analysis { get; init; } = null!;

    /// <summary>Gets the normalized, unique keys through a read-only view.</summary>
    public IReadOnlyList<TKey> Keys { get; }

    private sealed class KeyCollection(ReadOnlyMemory<TKey> keys) : IReadOnlyList<TKey>
    {
        public int Count => keys.Length;
        public TKey this[int index] => keys.Span[index];

        public IEnumerator<TKey> GetEnumerator()
        {
            for (int i = 0; i < keys.Length; i++)
                yield return keys.Span[i];
        }

        IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
    }
}