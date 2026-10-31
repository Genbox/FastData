namespace Genbox.FastData.Library.Import.Enums;

/// <summary>Describes the outcome of classifying a value file.</summary>
public enum ParserStatus : byte
{
    /// <summary>A storage type was selected.</summary>
    Success,

    /// <summary>The input contained no values.</summary>
    EmptyInput,

    /// <summary>A value exceeded the configured maximum line length.</summary>
    LineTooLong,

    /// <summary>No supported integer type can represent the integer-only data.</summary>
    IntegerOutOfRange,

    /// <summary>A value is outside the configured finite floating-point range.</summary>
    FloatingPointOutOfRange
}