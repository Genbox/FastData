using Genbox.FastData.Library.Import.Config;
using Genbox.FastData.Library.Import.Internal;
using Genbox.FastData.Library.Import.Models;

namespace Genbox.FastData.Library.Import.Tests.Code;

internal static class ParserTestHelper
{
    internal static ParserResult Parse(ReadOnlySpan<byte> contents, ParserConfig? config = null, int chunkSize = int.MaxValue)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(chunkSize, 1);

        ParserState state = new ParserState(config ?? new ParserConfig(), new byte[RangeClassifier.FloatingBoundaryPrefixCapacity]);

        while (!contents.IsEmpty)
        {
            int length = Math.Min(contents.Length, chunkSize);
            if (!state.Consume(contents[..length]))
                break;

            contents = contents[length..];
        }

        state.CompleteInput();
        return state.CreateResult();
    }
}