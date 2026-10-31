using Genbox.FastData.Library.Import.Enums;

namespace Genbox.FastData.Library.Import.Models;

public sealed record FileScanResult(string FilePath, TextEncoding SourceEncoding, StorageType DetectedStorageType, long PhysicalLineCount, int ValueCount, long FileLength);