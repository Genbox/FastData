using System.Text.RegularExpressions;
using Genbox.FastData.Generator.Harness.Benchmarks.Configuration;
using Genbox.FastData.Generator.Harness.Benchmarks.Results;
using Genbox.FastData.Generator.Harness.Execution;
using Genbox.FastData.Library.Testing.TestClasses;

namespace Genbox.FastData.Generator.Harness.Benchmarks.Catalog;

internal sealed class BenchmarkCatalog(HarnessBackend[] backends)
{
    private static readonly TimeSpan FilterMatchTimeout = TimeSpan.FromSeconds(1);

    private readonly Descriptor[] _descriptors = backends.Select(static backend => new Descriptor(backend.Name, x => new HarnessBenchmark(backend, x))).ToArray();

    public string[] LanguageNames => _descriptors.Select(x => x.Name).ToArray();

    public Selection[] Select(ITestData[] benchmarkData, Settings settings)
    {
        List<Selection> selections = [];

        foreach (Descriptor descriptor in GetDescriptors(settings))
        {
            ITestData[] data = GetMatches(benchmarkData, settings).Where(x => x.Descriptor == descriptor).Select(x => x.Data).ToArray();
            if (data.Length > 0)
                selections.Add(new Selection(descriptor.Factory, data));
        }

        return selections.ToArray();
    }

    public string[] GetMatchingNames(ITestData[] benchmarkData, Settings settings) => GetMatches(benchmarkData, settings).Select(x => x.Name).ToArray();

    // Every harness shares one results directory, so plots read all stored series, including other languages and template-era histories.
    public static IEnumerable<History> GetHistories(Settings settings, ResultStore resultStore)
    {
        Regex[] compiledFilters = CompileFilters(settings.Filters);

        foreach (string name in resultStore.ReadNames())
        {
            if (!MatchesAny(name, compiledFilters))
                continue;

            ResultEntry[] entries = resultStore.ReadHistory(name);
            if (entries.Length > 0)
                yield return new History(name, entries);
        }
    }

    public static string GetBenchmarkName(string harnessName, ITestData data) => harnessName + ".IR." + data.Identifier;

    private IEnumerable<(Descriptor Descriptor, ITestData Data, string Name)> GetMatches(ITestData[] benchmarkData, Settings settings)
    {
        Regex[] compiledFilters = CompileFilters(settings.Filters);

        foreach (Descriptor descriptor in GetDescriptors(settings))
        {
            foreach (ITestData data in benchmarkData)
            {
                string name = GetBenchmarkName(descriptor.Name, data);
                if (MatchesAny(name, compiledFilters) || MatchesAny(name.Replace(".IR.", ".", StringComparison.Ordinal), compiledFilters))
                    yield return (descriptor, data, name);
            }
        }
    }

    private IEnumerable<Descriptor> GetDescriptors(Settings settings)
    {
        if (settings.Languages.Length == 0)
            return _descriptors;

        return _descriptors.Where(x => settings.Languages.Any(y => string.Equals(x.Name, y, StringComparison.OrdinalIgnoreCase)));
    }

    private static bool MatchesAny(string benchmarkName, Regex[] compiledFilters)
    {
        foreach (Regex filter in compiledFilters)
        {
            if (filter.IsMatch(benchmarkName))
                return true;
        }

        return false;
    }

    private static Regex[] CompileFilters(string[] filters) => filters.Select(CompileFilter).ToArray();

    private static Regex CompileFilter(string filter)
    {
        string pattern = filter.Replace("*", ".*", StringComparison.Ordinal);
        return new Regex(pattern, RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.Compiled, FilterMatchTimeout);
    }

    private sealed record Descriptor(string Name, Func<DockerManager, BenchmarkBase> Factory);
}