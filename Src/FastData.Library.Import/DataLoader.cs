using System.Buffers;
using Genbox.FastData.Library.Import.Config;
using Genbox.FastData.Library.Import.Internal;
using Genbox.FastData.Library.Import.Models;

namespace Genbox.FastData.Library.Import;

/// <summary>Streams line-oriented data through a pooled segmented reader.</summary>
public static class DataLoader
{
    /// <summary>Streams non-empty, non-comment newline-delimited byte sequences with explicit loading configuration.</summary>
    /// <param name="stream">The input stream, which remains open after loading.</param>
    /// <param name="handler">Invoked for each non-empty, non-comment line without LF or one trailing CR, with its 1-based physical line number. The sequence is valid only during the call.</param>
    /// <param name="config">Read-buffer sizing and maximum logical-line-length configuration.</param>
    /// <param name="token">A token used to cancel the asynchronous read.</param>
    /// <returns>The complete physical-line and value counts.</returns>
    public static ValueTask<DataLoaderResult> ReadLinesAsync(Stream stream, Action<ReadOnlySequence<byte>, long> handler, DataLoaderConfig config, CancellationToken token = default)
    {
        ArgumentNullException.ThrowIfNull(handler);
        return Utf8LineReader.ReadAsync(stream, (line, lineNumber) =>
        {
            if (Utf8LineReader.IsValueLine(line))
                handler(line, lineNumber);

            return true;
        }, config, token);
    }
}