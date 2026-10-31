using System.Reflection;
using Genbox.FastData.Generator.Harness.Benchmarks;

namespace Genbox.FastData.Generator.Harness.Testing;

/// <summary>Entry points for the shared harness <c>Program</c>, which every language harness links.</summary>
public static class HarnessEntryPoint
{
    /// <summary>Runs benchmarks for every backend the harness assembly declares.</summary>
    /// <param name="harness">The language harness assembly.</param>
    /// <param name="args">The benchmark arguments, without the leading <c>benchmark</c> command.</param>
    public static Task<int> BenchmarkAsync(Assembly harness, string[] args)
    {
        ArgumentNullException.ThrowIfNull(harness);
        return BenchmarkEntryPoint.RunAsync(args, DiscoverBackends(harness));
    }

    // Backends need a public parameterless constructor; HarnessTests<TBackend> requires the same.
    private static HarnessBackend[] DiscoverBackends(Assembly harness) => harness.GetTypes()
                                                                                 .Where(static type => type is { IsAbstract: false } && typeof(HarnessBackend).IsAssignableFrom(type) && type.GetConstructor(Type.EmptyTypes) != null)
                                                                                 .Select(static type => (HarnessBackend)Activator.CreateInstance(type)!)
                                                                                 .OrderBy(static backend => backend.Name, StringComparer.Ordinal)
                                                                                 .ToArray();
}