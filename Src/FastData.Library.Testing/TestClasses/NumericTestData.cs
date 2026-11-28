using System.Numerics;
using Genbox.FastData.Config;
using Genbox.FastData.Enums;
using Genbox.FastData.Generators.Abstracts;

namespace Genbox.FastData.Library.Testing.TestClasses;

internal sealed class NumericTestData<TKey>(StructureType structureType, TKey[] keys, BenchmarkWorkload workload, int warmupCount = 5, int minSampleCount = 10, int maxSampleCount = 10, int targetIterationTimeMs = 100, double maxErrorPercent = 2.0d) : TestData<TKey>(structureType, keys, workload, warmupCount, minSampleCount, maxSampleCount, targetIterationTimeMs, maxErrorPercent) where TKey : unmanaged, INumber<TKey>, IMinMaxValue<TKey>
{
    public override string Generate(ICodeGenerator generator) => FastDataGenerator.Generate(Keys, new NumericDataConfig { StructureTypeOverride = StructureType, AllowApproximation = StructureType == StructureType.BloomFilter, EarlyExitConfig = new EarlyExitConfig { Disabled = true } }, generator).Source;
}