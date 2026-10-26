using System.Collections.ObjectModel;
using Genbox.FastData.Enums;
using Genbox.FastData.Generators;
using Genbox.FastData.Generators.Abstracts;
using Genbox.FastData.Generators.Expressions;

namespace Genbox.FastData.Internal;

internal sealed class PreparedGeneration<TKey, TValue>(ReadOnlyMemory<TKey> keys, GeneratorConfigBase configuration, StructureInfo info, IContext? context, string[] earlyExitNames, string? stringHashName, Func<IContext?> construct)
{
    private readonly Lazy<IContext> _context = new Lazy<IContext>(() => context ?? construct() ?? throw new InvalidOperationException($"Could not construct the requested structure {configuration.StructureType}."));
    internal GeneratorConfigBase Configuration => configuration;
    internal string[] EarlyExitNames => earlyExitNames;
    internal string? StringHashName => stringHashName;

    internal string Render(ICodeGenerator generator)
    {
        if (configuration is StringGeneratorConfig strings && generator.Encoding != strings.Encoding)
            throw new InvalidOperationException("The generator encoding must match the encoding used to analyze the keys.");

        return generator.Generate<TKey, TValue>(configuration, _context.Value);
    }

    internal GenerationInfo<TKey> ToInfo(Func<StructureType, GenerationInfo> analyzeCandidate, KeyAnalysis<TKey> analysis)
    {
        EarlyExitInfo[] exits = new EarlyExitInfo[earlyExitNames.Length];
        int exitIndex = 0;

        foreach (AnnotatedExpr expression in configuration.EarlyExits)
        {
            if (expression.Kind == ExprKind.EarlyExit)
            {
                exits[exitIndex] = new EarlyExitInfo(earlyExitNames[exitIndex], expression.ExpressionOperationCount);
                exitIndex++;
            }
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
        int keySize = Type.GetTypeCode(typeof(TKey)) switch
        {
            TypeCode.Byte or TypeCode.SByte => 1,
            TypeCode.Int16 or TypeCode.UInt16 or TypeCode.Char => 2,
            TypeCode.Int32 or TypeCode.UInt32 or TypeCode.Single => 4,
            _ => 8
        };

        long payload = 0;

        if (typeof(TKey) == typeof(string) && info.KeySlots > 0)
        {
            foreach (TKey key in keys.Span)
                payload += ((string)(object)key!).Length * 2L;
        }

        bool hasHashData = configuration is StringGeneratorConfig { HashInfo.AdditionalData.Length: > 0 };
        long keyBytes = (info.KeySlots * keySize) + payload;

        List<GenerationMemoryComponent> components = [new GenerationMemoryComponent("keys", keyBytes, typeof(TKey) == typeof(string)), new GenerationMemoryComponent("structure", info.OverheadBytes, info.IsEstimate)];
        if (hasHashData)
            components.Add(new GenerationMemoryComponent("hash auxiliary data", null, true));

        return new GenerationMemoryInfo(keyBytes + info.OverheadBytes, info.IsEstimate || hasHashData || typeof(TKey) == typeof(string), hasHashData ? (info.Note + " Hash auxiliary data is not included in the estimate.").Trim() : info.Note, components.AsReadOnly());
    }
}