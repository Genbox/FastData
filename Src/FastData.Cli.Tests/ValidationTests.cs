using System.Text;

namespace Genbox.FastData.Cli.Tests;

[Collection("CliTests")]
public sealed class ValidationTests : IDisposable
{
    private readonly List<string> _tempFiles = new List<string>();

    public void Dispose() => CleanupTempFiles(_tempFiles);

    private Task<string> WriteTempAsync(string content) => WriteTempFileAsync(_tempFiles, content);

    private async Task<string> WriteTempAsync(string content, Encoding? encoding)
    {
        encoding ??= new UTF8Encoding(false);

        string path = GetTempFilePath(_tempFiles, ".input");
        await File.WriteAllTextAsync(path, content + "\n", encoding, TestContext.Current.CancellationToken);
        return path;
    }

    [Fact]
    public async Task Generate_AnalysisLevelForStringKeys_Succeeds()
    {
        string inputFile = await WriteTempAsync("""
                                                one
                                                two
                                                """);

        (int exitCode, string output, string error) = await RunWithExitCodeAsync("csharp", "--analysis-level", "Fast", inputFile);

        Assert.Equal(0, exitCode);
        Assert.Empty(error);
        Assert.NotEmpty(output);
    }

    [Fact]
    public async Task Generate_CSharpClassOptions_AppliesNamespaceVisibilityAndType()
    {
        string inputFile = await WriteTempAsync("""
                                                one
                                                two
                                                """);

        (int exitCode, string output, string error) = await RunWithExitCodeAsync("csharp", "--namespace", "Custom.Namespace", "--class-visibility", "Public", "--class-type", "Struct", "--class-name", "CustomData", inputFile);

        Assert.Equal(0, exitCode);
        Assert.Empty(error);
        Assert.Contains("namespace Custom.Namespace;", output, StringComparison.Ordinal);
        Assert.Contains("public partial struct CustomData", output, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Generate_BloomFilterWithAllowApproximate_EmitsBloomFilter()
    {
        string inputFile = await WriteTempAsync("""
                                                one
                                                two
                                                """);

        (int exitCode, string output, string error) = await RunWithExitCodeAsync("csharp", "--structure-type", "BloomFilter", "--allow-approximate", inputFile);

        Assert.Equal(0, exitCode);
        Assert.Empty(error);
        Assert.Contains("// Structure: BloomFilter", output, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Generate_CharKeyType_EmitsCharKeys()
    {
        string inputFile = await WriteTempAsync("a\né\n東");

        (int exitCode, string output, string error) = await RunWithExitCodeAsync("csharp", "--key-type", "Char", inputFile);

        Assert.Equal(0, exitCode);
        Assert.Empty(error);
        Assert.Contains("char", output, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Generate_ValuesFile_EmitsTryLookup()
    {
        string inputFile = await WriteTempAsync("""
                                                one
                                                two
                                                """);

        string valuesFile = await WriteTempAsync("""
                                                 1
                                                 2
                                                 """, new UTF32Encoding(false, true, true));

        (int exitCode, string output, string error) = await RunWithExitCodeAsync("csharp", "--values-file", valuesFile, "--value-type", "Int32", inputFile);

        Assert.Equal(0, exitCode);
        Assert.Empty(error);
        Assert.Contains("TryLookup", output, StringComparison.Ordinal);
        Assert.Contains("int", output, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Help_KeyTypeOption_OmitsBool()
    {
        (int exitCode, string output, string error) = await RunWithExitCodeAsync("--help");

        Assert.Equal(0, exitCode);
        Assert.Empty(error);
        Assert.DoesNotContain("bool|", output, StringComparison.OrdinalIgnoreCase);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    public async Task Generate_NumericFileInSupportedEncoding_Succeeds(int encodingCase)
    {
        string inputFile = await WriteTempAsync("+1\n\n2", GetEncoding(encodingCase));

        (int exitCode, string output, string error) = await RunWithExitCodeAsync("csharp", "--key-type", "Int32", inputFile);

        Assert.Equal(0, exitCode);
        Assert.Empty(error);
        Assert.NotEmpty(output);
    }

    [Fact]
    public async Task Generate_AnalysisLevelForNumericKeys_Fails()
    {
        string inputFile = await WriteTempAsync("1");

        (int exitCode, string output, string error) = await RunWithExitCodeAsync("csharp", "--key-type", "Int32", "--analysis-level", "Fast", inputFile);

        Assert.Equal(-1, exitCode);
        Assert.Empty(output);
        Assert.Contains("AnalysisLevel is only supported for string keys.", error, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Generate_AllowApproximateWithValuesFile_Fails()
    {
        string inputFile = await WriteTempAsync("""
                                                one
                                                two
                                                """);

        string valuesFile = await WriteTempAsync("""
                                                 1
                                                 2
                                                 """);

        (int exitCode, string output, string error) = await RunWithExitCodeAsync("csharp", "--allow-approximate", "--values-file", valuesFile, "--value-type", "Int32", inputFile);

        Assert.Equal(-1, exitCode);
        Assert.Empty(output);
        Assert.Contains("Approximate matching is only supported for membership lookups.", error, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Generate_BloomFilterWithoutAllowApproximate_Fails()
    {
        string inputFile = await WriteTempAsync("""
                                                one
                                                two
                                                """);

        (int exitCode, string output, string error) = await RunWithExitCodeAsync("csharp", "--structure-type", "BloomFilter", inputFile);

        Assert.Equal(-1, exitCode);
        Assert.Empty(output);
        Assert.Contains("BloomFilter is approximate and requires --allow-approximate.", error, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Generate_IgnoreCaseForNumericKeys_Fails()
    {
        string inputFile = await WriteTempAsync("1");

        (int exitCode, string output, string error) = await RunWithExitCodeAsync("csharp", "--key-type", "Int32", "--ignore-case", inputFile);

        Assert.Equal(-1, exitCode);
        Assert.Empty(output);
        Assert.Contains("IgnoreCase is only supported for string keys.", error, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("ab")]
    public async Task Generate_MultipleCharactersForCharKey_Fails(string value)
    {
        string inputFile = await WriteTempAsync(value);

        (int exitCode, string output, string error) = await RunWithExitCodeAsync("csharp", "--key-type", "Char", inputFile);

        Assert.Equal(-1, exitCode);
        Assert.Empty(output);
        Assert.Contains("must contain exactly one UTF-16 character", error, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Generate_StringStructureForNumericKeys_Fails()
    {
        string inputFile = await WriteTempAsync("""
                                                1
                                                2
                                                """);

        (int exitCode, string output, string error) = await RunWithExitCodeAsync("csharp", "--key-type", "Int32", "--structure-type", "KeyLength", inputFile);

        Assert.Equal(-1, exitCode);
        Assert.Empty(output);
        Assert.Contains("Structure 'KeyLength' is not supported for numeric keys.", error, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Generate_PartiallyNumericInteger_Fails()
    {
        string inputFile = await WriteTempAsync("123abc");

        (int exitCode, string output, string error) = await RunWithExitCodeAsync("csharp", "--key-type", "Int32", inputFile);

        Assert.Equal(-1, exitCode);
        Assert.Empty(output);
        Assert.Contains("Line 1 is not a valid finite Int32 value.", error, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Generate_NumericStructureForStringKeys_Fails()
    {
        string inputFile = await WriteTempAsync("""
                                                one
                                                two
                                                """);

        (int exitCode, string output, string error) = await RunWithExitCodeAsync("csharp", "--structure-type", "BitSet", inputFile);

        Assert.Equal(-1, exitCode);
        Assert.Empty(output);
        Assert.Contains("Structure 'BitSet' is not supported for string keys.", error, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Generate_BlankLinesInStringInput_SkipsBlankLines()
    {
        string inputFile = await WriteTempAsync("\none\n\ntwo\n");

        (int exitCode, string output, string error) = await RunWithExitCodeAsync("csharp", inputFile);

        Assert.Equal(0, exitCode);
        Assert.Empty(error);
        Assert.Contains("\"one\"", output, StringComparison.Ordinal);
        Assert.Contains("\"two\"", output, StringComparison.Ordinal);
        Assert.DoesNotContain("\"\"", output, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Generate_StringInputWithUtf8Bom_StripsBom()
    {
        string inputFile = await WriteTempAsync("one\ntwo", Encoding.UTF8);

        (int exitCode, string output, string error) = await RunWithExitCodeAsync("csharp", inputFile);

        Assert.Equal(0, exitCode);
        Assert.Empty(error);
        Assert.DoesNotContain("\ufeff", output, StringComparison.Ordinal);
        Assert.Contains("\"one\"", output, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Generate_OutputFileOption_WritesSourceToFile()
    {
        string inputFile = await WriteTempAsync("""
                                                one
                                                two
                                                """);

        string outputFile = GetTempFilePath(_tempFiles, ".cs");

        (int exitCode, string output, string error) = await RunWithExitCodeAsync("csharp", "--output-file", outputFile, inputFile);

        Assert.Equal(0, exitCode);
        Assert.Empty(output);
        Assert.Empty(error);
        Assert.True(File.Exists(outputFile));
        string generated = await File.ReadAllTextAsync(outputFile, TestContext.Current.CancellationToken);
        Assert.Contains("internal static class FastData", generated, StringComparison.Ordinal);
    }

    private static Encoding GetEncoding(int encodingCase) => encodingCase switch
    {
        0 => new UTF8Encoding(true, true),
        1 => new UnicodeEncoding(false, true, true),
        2 => new UnicodeEncoding(true, true, true),
        3 => new UTF32Encoding(false, true, true),
        4 => new UTF32Encoding(true, true, true),
        _ => throw new ArgumentOutOfRangeException(nameof(encodingCase))
    };
}