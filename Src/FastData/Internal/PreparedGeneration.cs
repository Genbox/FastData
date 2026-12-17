using System.Collections.ObjectModel;
using Genbox.FastData.Enums;
using Genbox.FastData.Generators;
using Genbox.FastData.Generators.Abstracts;
using Genbox.FastData.Internal.Abstracts;

namespace Genbox.FastData.Internal;

internal sealed class PreparedGeneration<TKey, TValue>(ReadOnlyMemory<TKey> keys, ReadOnlyMemory<TValue> values, GeneratorConfigBase configuration, StructureInfo info, IContext? context, string[] earlyExitNames, string? stringHashName, IStructure<TKey, TValue, IContext> structure, KeyStorageInfo keyStorage)
{
    private readonly Lock _contextLock = new Lock();
    private IContext? _context = context;
    internal GeneratorConfigBase Configuration => configuration;
    internal string[] EarlyExitNames => earlyExitNames;
    internal string? StringHashName => stringHashName;

    internal string Render(ICodeGenerator generator, CancellationToken token)
    {
        if (configuration is StringGeneratorConfig strings && generator.Encoding != strings.Encoding)
            throw new InvalidOperationException("The generator encoding must match the encoding used to analyze the keys.");

        return generator.Generate<TKey, TValue>(configuration, GetContext(token));
    }

    // A cancelled construction caches nothing, so the next caller builds the structure again.
    private IContext GetContext(CancellationToken token)
    {
        lock (_contextLock)
            return _context ??= structure.Create(keys, values, token) ?? throw new InvalidOperationException($"Could not construct the requested structure {configuration.StructureType}.");
    }

    internal GenerationInfo<TKey> ToInfo(Func<StructureType, CancellationToken, GenerationInfo> analyzeCandidate, KeyAnalysis<TKey> analysis)
    {
        EarlyExitInfo[] exits = new EarlyExitInfo[earlyExitNames.Length];
        int exitIndex = 0;

        EarlyExitOperationCounter.Context countContext = new EarlyExitOperationCounter.Context(typeof(TKey));

        foreach (IEarlyExit exit in configuration.EarlyExits.Exits)
        {
            exits[exitIndex] = new EarlyExitInfo(earlyExitNames[exitIndex], EarlyExitOperationCounter.Count(configuration.EarlyExits.GetCondition(exit, countContext)));
            exitIndex++;
        }

        Dictionary<string, long> dimensions = new Dictionary<string, long>(StringComparer.Ordinal) { ["items"] = configuration.ItemCount };

        foreach ((string name, long value) in info.Dimensions)
            dimensions.Add(name, value);

        return new GenerationInfo<TKey>(keys)
        {
            Structure = configuration.StructureType,
            ItemCount = configuration.ItemCount,
            Encoding = configuration is StringGeneratorConfig strings ? strings.Encoding : null,
            HashFunction = configuration.HashFunction,
            EarlyExits = Array.AsReadOnly(exits),
            SupportedFeatures = info.Capabilities,
            RequiredFeatures = configuration.RequiredCapabilities,
            Dimensions = new ReadOnlyDictionary<string, long>(dimensions),
            MemoryUsage = GetMemoryUsage(),
            Analysis = analysis,
            AnalyzeCandidate = analyzeCandidate,
            Render = Render
        };
    }

    private GenerationMemoryInfo GetMemoryUsage()
    {
        bool hasHashData = configuration is StringGeneratorConfig { HashInfo.Program.Data.Count: > 0 };
        long keyBytes = (info.KeySlots * keyStorage.Size) + (info.KeySlots > 0 ? keyStorage.PayloadBytes : 0);

        List<GenerationMemoryComponent> components = [new GenerationMemoryComponent("keys", keyBytes, keyStorage.IsEstimate), new GenerationMemoryComponent("structure", info.OverheadBytes, info.IsEstimate)];
        if (hasHashData)
            components.Add(new GenerationMemoryComponent("hash auxiliary data", null, true));

        return new GenerationMemoryInfo(keyBytes + info.OverheadBytes, info.IsEstimate || hasHashData || keyStorage.IsEstimate, hasHashData ? (info.Note + " Hash auxiliary data is not included in the estimate.").Trim() : info.Note, components.AsReadOnly());
    }
}