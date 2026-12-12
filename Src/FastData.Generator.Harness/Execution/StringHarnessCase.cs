using Genbox.FastData.Config;
using Genbox.FastData.Enums;

namespace Genbox.FastData.Generator.Harness.Execution;

internal sealed class StringHarnessCase<TValue>(string name, StructureType structure, string[] keys, string[] misses, TValue[]? values = null, bool ignoreCase = false, DataConfig? configuration = null, string[]? alternateKeys = null, string? expectedHash = null)
    : HarnessCase<string, TValue>(name, structure, keys, misses, values, ignoreCase, configuration, alternateKeys, expectedHash)
{
    protected override GenerationInfo Analyze(DataConfig config, HarnessSourceGenerator generator) => FastDataGenerator.Analyze(Keys, (StringDataConfig)config, generator.Encoding, token: CancellationToken.None);

    protected override string GenerateCode(DataConfig config, HarnessSourceGenerator generator) => Values == null
        ? FastDataGenerator.Generate(Keys, (StringDataConfig)config, generator).Source
        : FastDataGenerator.GenerateKeyed(Keys, Values, (StringDataConfig)config, generator).Source;
}