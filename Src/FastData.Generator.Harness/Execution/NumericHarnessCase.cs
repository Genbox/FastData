using System.Numerics;
using Genbox.FastData.Config;
using Genbox.FastData.Enums;

namespace Genbox.FastData.Generator.Harness.Execution;

internal sealed class NumericHarnessCase<TKey, TValue>(string name, StructureType structure, TKey[] keys, TKey[] misses, TValue[]? values = null, bool ignoreCase = false, DataConfig? configuration = null, TKey[]? alternateKeys = null, string? expectedHash = null)
    : HarnessCase<TKey, TValue>(name, structure, keys, misses, values, ignoreCase, configuration, alternateKeys, expectedHash) where TKey : unmanaged, INumber<TKey>, IMinMaxValue<TKey>
{
    protected override GenerationInfo Analyze(DataConfig config, HarnessSourceGenerator generator) => FastDataGenerator.Analyze(Keys, (NumericDataConfig)config);

    protected override string GenerateCode(DataConfig config, HarnessSourceGenerator generator) => Values == null
        ? FastDataGenerator.Generate(Keys, (NumericDataConfig)config, generator).Source
        : FastDataGenerator.GenerateKeyed(Keys, Values, (NumericDataConfig)config, generator).Source;
}