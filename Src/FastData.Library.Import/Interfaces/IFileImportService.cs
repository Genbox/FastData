using Genbox.FastData.Library.Import.Models;

namespace Genbox.FastData.Library.Import.Interfaces;

public interface IFileImportService
{
    ValueTask<FileScanResult> ScanAsync(string filePath, CancellationToken token = default);
    ValueTask<IReadOnlyList<string>> ReadPreviewLinesAsync(string filePath, int maximumLineCount, CancellationToken token = default);

    /// <summary>Loads a caller-selected type in one pass without classification.</summary>
    ValueTask<T[]> ReadValuesAsync<T>(string filePath, CancellationToken token = default);

    ValueTask<T[]> ReadValuesAsync<T>(FileScanResult scanResult, CancellationToken token = default);

    /// <summary>Streams converted values and physical line numbers in one pass, returning line and value counts.</summary>
    ValueTask<DataLoaderResult> ReadValuesAsync<T>(string filePath, Action<T, long> handler, CancellationToken token = default);
}