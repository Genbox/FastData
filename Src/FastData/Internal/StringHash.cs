using Genbox.FastData.Config.Analysis;
using Genbox.FastData.Enums;
using Genbox.FastData.Generators.StringHash;
using Genbox.FastData.Generators.StringHash.Framework;
using Genbox.FastData.Internal.Analysis;
using Genbox.FastData.Internal.Analysis.Properties;
using Microsoft.Extensions.Logging;

namespace Genbox.FastData.Internal;

internal static class StringHash
{
    internal static StringHashFunc GetHashFunc(ReadOnlySpan<string> keys, StringKeyProperties props, GeneratorEncoding encoding, ILoggerFactory factory, StringAnalyzerConfig? config, bool ignoreCase = false)
    {
        if (config == null)
            return DefaultStringHash.GetInstance(encoding, ignoreCase).GetProgram().Compile();

        Candidate candidate = HashBenchmark.GetBestHash(keys, props, config, factory, encoding, true, ignoreCase, token: CancellationToken.None);
        return candidate.GetHashFunc();
    }
}