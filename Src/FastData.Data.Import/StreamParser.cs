using System.Buffers;
using System.ComponentModel.DataAnnotations;
using Genbox.FastData.Data.Import.Config;
using Genbox.FastData.Data.Import.Internal;
using Genbox.FastData.Data.Import.Models;

namespace Genbox.FastData.Data.Import;

/// <summary>Classifies newline-delimited values from a forward-only UTF-8 stream.</summary>
public static class StreamParser
{
    /// <summary>Scans a stream from its current position and selects a common numeric type or String.</summary>
    /// <param name="stream">A readable UTF-8 stream containing one value per physical line.</param>
    /// <param name="config">Optional scanner configuration.</param>
    /// <param name="token">A token used to cancel reading and classification.</param>
    /// <returns>The scan status, selected type, physical line and value counts, and aggregate numeric metadata.</returns>
    /// <remarks>String and successful numeric scans consume through EOF. Length and floating-point range failures stop further reads; an integer without a common integer type is reported at the end. The stream is not closed.</remarks>
    public static async ValueTask<ParserResult> ParseAsync(Stream stream, ParserConfig? config = null, CancellationToken token = default)
    {
        ArgumentNullException.ThrowIfNull(stream);
        config ??= new ParserConfig();
        Validator.ValidateObject(config, new ValidationContext(config), validateAllProperties: true);

        if (!stream.CanRead)
            throw new ArgumentException("Stream must be readable.", nameof(stream));

        byte[] buffer = ArrayPool<byte>.Shared.Rent(config.BufferSize);

        // Range checks need only a bounded leading significand, not a copy of each complete token.
        byte[] prefix = ArrayPool<byte>.Shared.Rent(RangeClassifier.FloatingBoundaryPrefixCapacity);

        try
        {
            ParserState state = new ParserState(config, prefix);

            while (true)
            {
                int bytesRead = await stream.ReadAsync(buffer.AsMemory(0, config.BufferSize), token).ConfigureAwait(false);

                // Streams may ignore the token, so check after each read as well.
                token.ThrowIfCancellationRequested();

                if (bytesRead == 0)
                    break;

                if (!state.Consume(buffer.AsSpan(0, bytesRead)))
                    return state.CreateResult();
            }

            state.CompleteInput();
            return state.CreateResult();
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(prefix);
            ArrayPool<byte>.Shared.Return(buffer);
        }
    }
}