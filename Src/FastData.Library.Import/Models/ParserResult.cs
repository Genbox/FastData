using System.Runtime.InteropServices;
using Genbox.FastData.Library.Import.Enums;

namespace Genbox.FastData.Library.Import.Models;

/// <summary>Contains the outcome and aggregate metadata from stream classification.</summary>
/// <param name="Status">The scan status.</param>
/// <param name="StorageType">The selected storage type, or <see cref="Enums.StorageType.None" /> on failure.</param>
/// <param name="PhysicalLineCount">The physical lines completed before classification ended.</param>
/// <param name="ValueCount">The completed non-empty lines after trimming one trailing carriage return.</param>
/// <param name="ErrorLine">The first one-based error line, or zero on success and empty input.</param>
[StructLayout(LayoutKind.Auto)]
public readonly record struct ParserResult(ParserStatus Status, StorageType StorageType, long PhysicalLineCount, long ValueCount, long ErrorLine);