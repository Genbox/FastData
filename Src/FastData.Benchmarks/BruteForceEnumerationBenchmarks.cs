using Genbox.FastData.Config.Analysis;
using Genbox.FastData.Enums;
using Genbox.FastData.Internal.Analysis;
using Genbox.FastData.Internal.Analysis.Analyzers;
using Genbox.FastData.Internal.Analysis.Properties;
using Microsoft.Extensions.Logging.Abstractions;

namespace Genbox.FastData.Benchmarks;

[MemoryDiagnoser]
public class BruteForceEnumerationBenchmarks
{
    private readonly SegmentGeneratorConfig _segments = new SegmentGeneratorConfig
    {
        DeltaGeneratorConfig = null,
        BruteForceGeneratorConfig = null,
        EdgeGramGeneratorConfig = null
    };
    private BruteForceAnalyzer _analyzer = null!;
    private BruteForceAnalyzerConfig _config = null!;
    private string[] _keys = null!;
    private StringKeyProperties _properties = null!;
    private Simulator _simulator = null!;

    [Params(32, 10000)]
    public int MaxAttempts { get; set; }

    [Params(false, true)]
    public bool ReuseAnalyzer { get; set; }

    [GlobalSetup]
    public void Setup()
    {
        // Equal keys prevent a perfect candidate from ending the exhaustive search early.
        _keys = Enumerable.Repeat("same", 32).ToArray();
        _properties = KeyAnalyzer.GetStringProperties(_keys, false, GeneratorEncoding.Utf8Bytes, token: CancellationToken.None);
        _simulator = new Simulator(_keys, GeneratorEncoding.Utf8Bytes);
        _config = new BruteForceAnalyzerConfig { MaxAttempts = MaxAttempts };
        _analyzer = Create();
    }

    [Benchmark]
    public int Search()
    {
        BruteForceAnalyzer analyzer = ReuseAnalyzer ? _analyzer : Create();
        int result = 0;
        foreach (Candidate candidate in analyzer.GetCandidates(_keys))
            result += candidate.Collisions;

        return result;
    }

    private BruteForceAnalyzer Create() => new BruteForceAnalyzer(_properties, _config, _segments, _simulator, NullLogger<BruteForceAnalyzer>.Instance);
}