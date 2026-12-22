using System.Globalization;
using System.Text;
using Genbox.FastData.Config.Analysis;
using Genbox.FastData.Enums;
using Genbox.FastData.Generators.StringHash;
using Genbox.FastData.Generators.StringHash.Framework;
using Genbox.FastData.Internal.Analysis;
using Genbox.FastData.Internal.Analysis.Analyzers;
using Genbox.FastData.Internal.Analysis.Properties;
using Microsoft.Extensions.Logging.Abstractions;

namespace Genbox.FastData.Tests;

// The expected values were printed by GNU gperf. See Vectors/README.md.
public class GPerfVectorTests
{
    public static TheoryData<int> GetCases() => [.. Enumerable.Range(0, VectorFile.Read("GPerf.txt").Length)];

    private static (GPerfAnalyzerConfig Config, bool IgnoreCase) ParseOptions(string text)
    {
        GPerfAnalyzerConfig config = new GPerfAnalyzerConfig();
        bool ignoreCase = false;

        if (text.StartsWith("-k,", StringComparison.Ordinal))
            return (config with { KeyPositions = text[3..] }, false);

        Queue<string> options = new Queue<string>(text.Split(','));

        while (options.TryDequeue(out string? option))
        {
            switch (option)
            {
                case "-":
                    break;
                case "--ignore-case":
                    ignoreCase = true;
                    break;
                case "-7":
                    config = config with { SevenBit = true };
                    break;
                case "-n":
                    config = config with { NoLength = true };
                    break;
                case "-m":
                    config = config with { MultipleIterations = Number() };
                    break;
                case "-i":
                    config = config with { InitialAssociationValue = Number() };
                    break;
                case "-j":
                    config = config with { Jump = Number() };
                    break;
                case "-s":
                    config = config with { SizeMultiple = double.Parse(options.Dequeue(), CultureInfo.InvariantCulture) };
                    break;
                default:
                    throw new InvalidOperationException("Unknown gperf option " + option);
            }
        }

        return (config, ignoreCase);

        int Number() => int.Parse(options.Dequeue(), CultureInfo.InvariantCulture);
    }

    private static IEnumerable<string> RunLengths(int[] values)
    {
        for (int start = 0, end; start < values.Length; start = end)
        {
            end = start;
            while (end < values.Length && values[end] == values[start])
                end++;

            yield return string.Create(CultureInfo.InvariantCulture, $"{values[start]}*{end - start}");
        }
    }

    private static string Join(IEnumerable<string> items) => string.Join(',', items) is { Length: > 0 } text ? text : "-";

    [Theory]
    [MemberData(nameof(GetCases))]
    public void GetCandidates_UpstreamKeywords_MatchesPositionsIncrementsAndValues(int index)
    {
        string[] line = VectorFile.Read("GPerf.txt")[index];
        string[] keywords = [.. line[2].Split(',').Select(Uri.UnescapeDataString)];
        (GPerfAnalyzerConfig config, bool ignoreCase) = ParseOptions(line[1]);

        StringKeyProperties properties = KeyAnalyzer.GetStringProperties(keywords, ignoreCase, GeneratorEncoding.Utf8Bytes, TestContext.Current.CancellationToken);
        GPerfAnalyzer analyzer = new GPerfAnalyzer(keywords.Length, properties, config, new Simulator(keywords, GeneratorEncoding.Utf8Bytes), NullLogger<GPerfAnalyzer>.Instance, GeneratorEncoding.Utf8Bytes, ignoreCase);
        Candidate[] candidates = [.. analyzer.GetCandidates(keywords)];

        if (string.Equals(line[3], "none", StringComparison.Ordinal))
        {
            Assert.Empty(candidates);
            return;
        }

        GPerfStringHash hash = Assert.IsType<GPerfStringHash>(Assert.Single(candidates).StringHash);

        // gperf does not print the positions it was given.
        if (!string.Equals(line[3], "given", StringComparison.Ordinal))
            Assert.Equal(line[3], Join(hash.Positions.Order().Select(static x => x.ToString(CultureInfo.InvariantCulture))));

        Assert.Equal(line[4], Join(hash.AlphaIncrements.Select(static (x, i) => (Increment: x, Position: i + 1)).Where(static x => x.Increment != 0).Select(static x => string.Create(CultureInfo.InvariantCulture, $"{x.Position}:+{x.Increment}"))));

        // Without positions the hash is the length, and gperf prints no table.
        Assert.Equal(line[5], hash.Positions.Length == 0 ? "-" : Join(RunLengths(hash.AssociationValues)));

        StringHashFunc program = hash.GetProgram().Compile();
        ulong[] hashes = [.. keywords.Select(Encoding.UTF8.GetBytes).Select(x => program(x, x.Length))];
        Assert.Equal(string.Join(' ', line[6..]), string.Create(CultureInfo.InvariantCulture, $"{hashes.Min()} {hashes.Max()}"));
    }
}