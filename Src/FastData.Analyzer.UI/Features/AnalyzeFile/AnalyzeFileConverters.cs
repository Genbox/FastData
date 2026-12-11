using Avalonia.Data.Converters;
using Genbox.FastData.Library.Import.Enums;

namespace Genbox.FastData.Analyzer.UI.Features.AnalyzeFile;

/// <summary>Value converters used by <see cref="AnalyzeFileWindow" />.</summary>
internal static class AnalyzeFileConverters
{
    /// <summary>Displays <see cref="StorageType.None" /> as "Auto", which uses the detected type.</summary>
    public static FuncValueConverter<StorageType, string> DataTypeName { get; } = new FuncValueConverter<StorageType, string>(static type => type == StorageType.None ? "Auto" : type.ToString());
}