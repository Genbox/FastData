using System.Diagnostics.CodeAnalysis;
using System.Security;
using System.Text;
using Genbox.FastData.Library.Import.Config;
using Genbox.FastData.Library.Import.Enums;
using Genbox.FastData.Library.Import.Interfaces;
using Genbox.FastData.Library.Import.Internal;
using Genbox.FastData.Library.Import.Models;

namespace Genbox.FastData.Library.Import;

public sealed class FileImportService : IFileImportService
{
    private const int PreviewByteLimit = 1024 * 1024;
    private static readonly DataLoaderConfig LoaderConfig = new DataLoaderConfig { BufferSize = 64 * 1024, MinimumReadSize = 64 * 1024 };
    private static readonly ParserConfig ParserConfig = new ParserConfig { BufferSize = 64 * 1024 };
    private static readonly DataLoaderConfig PreviewConfig = new DataLoaderConfig { BufferSize = 4096, MaximumLineLength = PreviewByteLimit };

    public async ValueTask<FileScanResult> ScanAsync(string filePath, CancellationToken token = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(filePath);

        string fullPath = Path.GetFullPath(filePath);
        await using FileStream fileStream = FileHandler.OpenFileStream(fullPath);
        await using Stream utf8Stream = FileHandler.TranscodeToUTF8(fileStream, out TextEncoding sourceEncoding);
        ParserResult scan = await StreamParser.ParseAsync(utf8Stream, ParserConfig, token).ConfigureAwait(false);
        StorageType detectedStorageType = GetDetectedStorageType(in scan);

        if (scan.ValueCount > Array.MaxLength)
            throw new InvalidDataException($"The file contains {scan.ValueCount:N0} values, exceeding the supported limit of {Array.MaxLength:N0}.");

        return new FileScanResult(fullPath, sourceEncoding, detectedStorageType, scan.PhysicalLineCount, (int)scan.ValueCount, fileStream.Length);
    }

    /// <summary>Reads the first physical lines using the same strict transcoding as scanning and loading; unreadable previews are empty, and a line over the preview limit ends the preview.</summary>
    public async ValueTask<IReadOnlyList<string>> ReadPreviewLinesAsync(string filePath, int maximumLineCount, CancellationToken token = default)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(maximumLineCount);

        try
        {
            await using FileStream fileStream = FileHandler.OpenFileStream(filePath);
            await using Stream utf8Stream = FileHandler.TranscodeToUTF8(fileStream, out _);
            List<string> lines = new List<string>();
            int byteCount = 0;

            try
            {
                await Utf8LineReader.ReadAsync(utf8Stream, (line, _) =>
                {
                    // Include one byte per physical line so even empty lines consume the preview budget.
                    if (line.Length >= PreviewByteLimit - byteCount)
                        return false;
                    byteCount += (int)line.Length + 1;
                    lines.Add(FileHandler.StrictUtf8.GetString(line));
                    return lines.Count < maximumLineCount && byteCount < PreviewByteLimit;
                }, PreviewConfig, token).ConfigureAwait(false);
            }
            catch (InvalidDataException)
            {
                // A line beyond the preview line limit ends the preview; the lines before it remain valid.
            }

            return lines;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or SecurityException or DecoderFallbackException)
        {
            return [];
        }
    }

    /// <summary>Loads non-empty file lines into a typed array in one pass without classification.</summary>
    public async ValueTask<T[]> ReadValuesAsync<T>(string filePath, CancellationToken token = default)
    {
        _ = StorageTypes.Of<T>();
        using PooledArray<T> values = new PooledArray<T>();
        await ReadValuesAsync<T>(filePath, (value, _) => values.Add(value), token).ConfigureAwait(false);
        return values.ToArray();
    }

    public async ValueTask<T[]> ReadValuesAsync<T>(FileScanResult scanResult, CancellationToken token = default)
    {
        ArgumentNullException.ThrowIfNull(scanResult);
        _ = StorageTypes.Of<T>();

        await using Stream utf8Stream = OpenValueStream(scanResult.FilePath, scanResult.FileLength);

        T[] values = GC.AllocateUninitializedArray<T>(scanResult.ValueCount);
        int count = 0;

        await ReadValuesAsync<T>(utf8Stream, (value, _) =>
        {
            if (count == values.Length)
                throw CreateChangedFileException();

            values[count++] = value;
        }, token).ConfigureAwait(false);

        if (count != values.Length)
            throw CreateChangedFileException();

        return values;
    }

    public async ValueTask<Array> ReadValuesAsync(FileScanResult scanResult, StorageType storageType, CancellationToken token = default) => storageType switch
    {
        StorageType.SByte => await ReadValuesAsync<sbyte>(scanResult, token).ConfigureAwait(false),
        StorageType.Byte => await ReadValuesAsync<byte>(scanResult, token).ConfigureAwait(false),
        StorageType.Int16 => await ReadValuesAsync<short>(scanResult, token).ConfigureAwait(false),
        StorageType.UInt16 => await ReadValuesAsync<ushort>(scanResult, token).ConfigureAwait(false),
        StorageType.Int32 => await ReadValuesAsync<int>(scanResult, token).ConfigureAwait(false),
        StorageType.UInt32 => await ReadValuesAsync<uint>(scanResult, token).ConfigureAwait(false),
        StorageType.Int64 => await ReadValuesAsync<long>(scanResult, token).ConfigureAwait(false),
        StorageType.UInt64 => await ReadValuesAsync<ulong>(scanResult, token).ConfigureAwait(false),
        StorageType.Single => await ReadValuesAsync<float>(scanResult, token).ConfigureAwait(false),
        StorageType.Double => await ReadValuesAsync<double>(scanResult, token).ConfigureAwait(false),
        StorageType.Char => await ReadValuesAsync<char>(scanResult, token).ConfigureAwait(false),
        StorageType.String => await ReadValuesAsync<string>(scanResult, token).ConfigureAwait(false),
        _ => throw new ArgumentOutOfRangeException(nameof(storageType), storageType, "A concrete storage type is required for parsing.")
    };

    public async ValueTask<Array> ReadValuesAsync(string filePath, StorageType storageType, CancellationToken token = default) => storageType switch
    {
        StorageType.SByte => await ReadValuesAsync<sbyte>(filePath, token).ConfigureAwait(false),
        StorageType.Byte => await ReadValuesAsync<byte>(filePath, token).ConfigureAwait(false),
        StorageType.Int16 => await ReadValuesAsync<short>(filePath, token).ConfigureAwait(false),
        StorageType.UInt16 => await ReadValuesAsync<ushort>(filePath, token).ConfigureAwait(false),
        StorageType.Int32 => await ReadValuesAsync<int>(filePath, token).ConfigureAwait(false),
        StorageType.UInt32 => await ReadValuesAsync<uint>(filePath, token).ConfigureAwait(false),
        StorageType.Int64 => await ReadValuesAsync<long>(filePath, token).ConfigureAwait(false),
        StorageType.UInt64 => await ReadValuesAsync<ulong>(filePath, token).ConfigureAwait(false),
        StorageType.Single => await ReadValuesAsync<float>(filePath, token).ConfigureAwait(false),
        StorageType.Double => await ReadValuesAsync<double>(filePath, token).ConfigureAwait(false),
        StorageType.Char => await ReadValuesAsync<char>(filePath, token).ConfigureAwait(false),
        StorageType.String => await ReadValuesAsync<string>(filePath, token).ConfigureAwait(false),
        _ => throw new ArgumentOutOfRangeException(nameof(storageType), storageType, "A concrete storage type is required for parsing.")
    };

    /// <summary>Converts non-empty file lines in one pass without scanning or allocating a destination array.</summary>
    /// <param name="filePath">The path to a supported Unicode text file.</param>
    /// <param name="handler">Invoked synchronously with each converted value and its 1-based physical line number.</param>
    /// <param name="token">A token used to cancel the asynchronous read.</param>
    /// <returns>The physical-line and non-empty value counts.</returns>
    /// <remarks>The caller chooses the value type. Values delivered before a read, conversion, or callback failure are not rolled back.</remarks>
    public async ValueTask<DataLoaderResult> ReadValuesAsync<T>(string filePath, Action<T, long> handler, CancellationToken token = default)
    {
        ArgumentNullException.ThrowIfNull(handler);
        await using Stream utf8Stream = OpenValueStream(filePath);
        return await ReadValuesAsync(utf8Stream, handler, token).ConfigureAwait(false);
    }

    private static ValueTask<DataLoaderResult> ReadValuesAsync<T>(Stream stream, Action<T, long> handler, CancellationToken token) =>
        DataLoader.ReadLinesAsync(stream, (line, lineNumber) => handler(ValueParser.Parse<T>(line, lineNumber), lineNumber), LoaderConfig, token);

    [SuppressMessage("IDisposableAnalyzers.Correctness", "IDISP001:Dispose created", Justification = "Ownership transfers to the returned stream; construction failures dispose the file.")]
    private static Stream OpenValueStream(string filePath, long? expectedLength = null)
    {
        FileStream fileStream = FileHandler.OpenFileStream(filePath);

        try
        {
            if (expectedLength.HasValue && fileStream.Length != expectedLength.Value)
                throw CreateChangedFileException();

            return FileHandler.TranscodeToUTF8(fileStream, out _);
        }
        catch
        {
            fileStream.Dispose();
            throw;
        }
    }

    private static StorageType GetDetectedStorageType(in ParserResult scan) => scan.Status switch
    {
        ParserStatus.Success => scan.StorageType,
        ParserStatus.EmptyInput => throw new InvalidDataException("No values were found in the selected file."),
        ParserStatus.LineTooLong => throw new InvalidDataException($"Line {scan.ErrorLine:N0} exceeds the supported limit of {ParserConfig.MaximumLineLength:N0} bytes."),
        ParserStatus.IntegerOutOfRange => throw new InvalidDataException($"Line {scan.ErrorLine:N0} has no common supported integer type."),
        ParserStatus.FloatingPointOutOfRange => throw new InvalidDataException($"Line {scan.ErrorLine:N0} is outside the supported finite floating-point range."),
        _ => throw new InvalidDataException($"The parser returned unexpected status {scan.Status}.")
    };

    private static InvalidOperationException CreateChangedFileException() => new InvalidOperationException("The selected file changed since it was scanned. Select the file again.");
}