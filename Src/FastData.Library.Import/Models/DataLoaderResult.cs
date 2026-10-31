using System.Runtime.InteropServices;

namespace Genbox.FastData.Library.Import.Models;

/// <summary>Contains aggregate counts from loading line-oriented data.</summary>
[StructLayout(LayoutKind.Auto)]
public readonly record struct DataLoaderResult
{
    internal DataLoaderResult(long physicalLineCount, long valueCount)
    {
        PhysicalLineCount = physicalLineCount;
        ValueCount = valueCount;
    }

    /// <summary>Gets the number of LF-terminated physical lines plus a final unterminated line.</summary>
    public long PhysicalLineCount { get; }

    /// <summary>Gets the number of non-empty lines after removing one trailing carriage return.</summary>
    public long ValueCount { get; }
}