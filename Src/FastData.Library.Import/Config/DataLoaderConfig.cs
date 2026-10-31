using System.ComponentModel.DataAnnotations;
using Genbox.FastData.Library.Import.Internal;

namespace Genbox.FastData.Library.Import.Config;

/// <summary>Configures pooled segmented line loading.</summary>
public sealed class DataLoaderConfig : IValidatableObject
{
    /// <summary>Gets the maximum UTF-8 bytes allowed in one logical line, excluding LF and one trailing CR.</summary>
    [Range(1, int.MaxValue)]
    public int MaximumLineLength { get; init; } = ImportConstants.MaximumLineLength;

    /// <summary>Gets the minimum pooled read-buffer size. Must not be less than <see cref="MinimumReadSize" />.</summary>
    [Range(1, int.MaxValue)]
    public int BufferSize { get; init; } = 4096;

    /// <summary>Gets the remaining-buffer threshold below which a partial line retains its buffer and reading continues in another pooled buffer.</summary>
    [Range(1, int.MaxValue)]
    public int MinimumReadSize { get; init; } = 1024;

    public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        if (MinimumReadSize > BufferSize)
            yield return new ValidationResult($"{nameof(MinimumReadSize)} must not exceed {nameof(BufferSize)}.", [nameof(MinimumReadSize), nameof(BufferSize)]);
    }
}