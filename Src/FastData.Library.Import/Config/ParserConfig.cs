using System.ComponentModel.DataAnnotations;
using Genbox.FastData.Library.Import.Internal;

namespace Genbox.FastData.Library.Import.Config;

/// <summary>Configures streaming numeric file classification.</summary>
public sealed class ParserConfig
{
    /// <summary>Gets the requested pooled read-buffer size.</summary>
    [Range(1, int.MaxValue)]
    public int BufferSize { get; init; } = 1048576;

    /// <summary>Gets the maximum UTF-8 bytes allowed in one value, excluding LF and one trailing CR.</summary>
    [Range(1, int.MaxValue)]
    public int MaximumLineLength { get; init; } = ImportConstants.MaximumLineLength;
}