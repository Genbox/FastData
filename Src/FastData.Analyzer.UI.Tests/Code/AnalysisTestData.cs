using Genbox.FastData.Analyzer.UI.Analysis;
using Genbox.FastData.Library.Import.Enums;
using Genbox.FastData.Library.Import.Models;

namespace Genbox.FastData.Analyzer.UI.Tests.Code;

internal static class AnalysisTestData
{
    internal static FileScanResult CreateScan(AnalysisResult analysis) => new FileScanResult("prepared-values.txt", TextEncoding.Utf8, Enum.Parse<StorageType>(analysis.DataType.ToString(), false), analysis.UniqueCount, analysis.UniqueCount, 0);
}