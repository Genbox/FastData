using System.Globalization;
using System.Text;
using Genbox.FastData.Library.Import.Enums;
using Genbox.FastData.Library.Import.Models;
using static Genbox.FastData.Library.Import.Tests.Code.TestData;

namespace Genbox.FastData.Library.Import.Tests;

public class FileImportServiceTests
{
    private static readonly string[] UnicodeStrings = ["alpha\rpart", "β﻿eta"];
    private readonly FileImportService _service = new FileImportService();

    [Fact]
    public async Task ReadPreviewLinesAsync_LineAboveLimit_StopsBeforeIt()
    {
        string path = CreateTempFile($"first\n\nthird\n{new string('x', (1024 * 1024) + 1)}\nlast\n", GetEncoding(TextEncoding.Utf8, false));

        try
        {
            IReadOnlyList<string> preview = await _service.ReadPreviewLinesAsync(path, 10, TestContext.Current.CancellationToken);

            Assert.Equal(["first", "", "third"], preview);
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public async Task ReadValuesAsync_ManyIntegersInUtf16File_ReturnsEveryValue()
    {
        int[] expected = Enumerable.Range(-1024, 2049).ToArray();
        string contents = "\n" + string.Join("\r\n", expected.Select(static value => value.ToString(CultureInfo.InvariantCulture)));
        string path = CreateTempFile(contents, GetEncoding(TextEncoding.Utf16LittleEndian, true));

        try
        {
            int[] values = await _service.ReadValuesAsync<int>(path, TestContext.Current.CancellationToken);

            Assert.Equal(expected, values);
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public async Task ReadValuesAsync_CharacterFile_ReturnsCharacters()
    {
        string path = CreateTempFile("a\né\n東", GetEncoding(TextEncoding.Utf8, false));

        try
        {
            char[] values = await _service.ReadValuesAsync<char>(path, TestContext.Current.CancellationToken);

            Assert.Equal(['a', 'é', '東'], values);
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public async Task ReadValuesAsync_ExplicitStorageType_ReturnsArrayOfThatType()
    {
        string path = CreateTempFile("1\n2\n3\n", GetEncoding(TextEncoding.Utf8, false));

        try
        {
            FileScanResult result = await _service.ScanAsync(path, TestContext.Current.CancellationToken);

            Array longs = await _service.ReadValuesAsync(result, StorageType.Int64, TestContext.Current.CancellationToken);
            Array strings = await _service.ReadValuesAsync(result, StorageType.String, TestContext.Current.CancellationToken);

            Assert.Equal([1L, 2L, 3L], Assert.IsType<long[]>(longs));
            Assert.Equal(["1", "2", "3"], Assert.IsType<string[]>(strings));
            await Assert.ThrowsAsync<ArgumentOutOfRangeException>(async () => await _service.ReadValuesAsync(result, StorageType.None, TestContext.Current.CancellationToken));
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public async Task ReadValuesAsync_ValueCallback_ReceivesValuesWithPhysicalLineNumbers()
    {
        string path = CreateTempFile("\r\n+128\r\n\n-3\n65536", GetEncoding(TextEncoding.Utf8, false));

        try
        {
            List<(long LineNumber, int Value)> values = new List<(long LineNumber, int Value)>();
            DataLoaderResult result = await _service.ReadValuesAsync<int>(path,
                (value, lineNumber) => values.Add((lineNumber, value)), TestContext.Current.CancellationToken);

            Assert.Equal([(2L, 128), (4L, -3), (5L, 65536)], values);
            Assert.Equal(5, result.PhysicalLineCount);
            Assert.Equal(3, result.ValueCount);
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Theory]
    [InlineData(TextEncoding.Utf8, false)]
    [InlineData(TextEncoding.Utf16LittleEndian, true)]
    public async Task ScanReadAndPreviewAsync_UnicodeStringsInSupportedEncoding_ReturnsTranscodedValues(TextEncoding encoding, bool includePreamble)
    {
        string path = CreateTempFile(string.Join('\n', UnicodeStrings) + '\n', GetEncoding(encoding, includePreamble));

        try
        {
            FileScanResult result = await _service.ScanAsync(path, TestContext.Current.CancellationToken);
            string[] values = await _service.ReadValuesAsync<string>(result, TestContext.Current.CancellationToken);
            IReadOnlyList<string> preview = await _service.ReadPreviewLinesAsync(path, 1, TestContext.Current.CancellationToken);

            List<string> streamed = new List<string>();
            DataLoaderResult streamedResult = await _service.ReadValuesAsync<string>(path, (value, _) => streamed.Add(value), TestContext.Current.CancellationToken);

            Assert.Equal(UnicodeStrings, streamed, StringComparer.Ordinal);
            Assert.Equal(2, streamedResult.PhysicalLineCount);
            Assert.Equal(2, streamedResult.ValueCount);
            Assert.Equal(encoding, result.SourceEncoding);
            Assert.Equal(StorageType.String, result.DetectedStorageType);
            Assert.Equal(UnicodeStrings, values);
            Assert.Equal([UnicodeStrings[0]], preview);
        }
        finally
        {
            File.Delete(path);
        }
    }

    private static string CreateTempFile(string contents, Encoding encoding)
    {
        string path = Path.Combine(Path.GetTempPath(), $"fastdata-import-{Guid.NewGuid():N}.txt");
        File.WriteAllBytes(path, Encode(contents, encoding));
        return path;
    }
}