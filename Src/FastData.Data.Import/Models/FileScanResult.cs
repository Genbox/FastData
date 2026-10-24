using Genbox.FastData.Data.Import.Enums;

namespace Genbox.FastData.Data.Import.Models;

public sealed record FileScanResult(string FilePath, TextEncoding SourceEncoding, StorageType DetectedStorageType, long PhysicalLineCount, int ValueCount, long FileLength);