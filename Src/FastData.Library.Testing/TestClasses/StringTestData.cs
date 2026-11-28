using Genbox.FastData.Config;
using Genbox.FastData.Enums;
using Genbox.FastData.Generators.Abstracts;

namespace Genbox.FastData.Library.Testing.TestClasses;

internal sealed class StringTestData(StructureType structureType, string[] keys, BenchmarkWorkload workload, int warmupCount = 5, int minSampleCount = 10, int maxSampleCount = 10, int targetIterationTimeMs = 100, double maxErrorPercent = 2.0d) : TestData<string>(structureType, keys, workload, warmupCount, minSampleCount, maxSampleCount, targetIterationTimeMs, maxErrorPercent)
{
    public override string Generate(ICodeGenerator generator) => FastDataGenerator.Generate(Keys, new StringDataConfig { StructureTypeOverride = StructureType, AllowApproximation = StructureType == StructureType.BloomFilter, EarlyExitConfig = new EarlyExitConfig { Disabled = true } }, generator).Source;
}