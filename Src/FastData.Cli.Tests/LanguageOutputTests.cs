namespace Genbox.FastData.Cli.Tests;

[Collection("CliTests")]
public class LanguageOutputTests
{
    [Fact]
    public async Task Generate_CPlusPlusHashTableFromStrings_MatchesSnapshot() => await VerifyOutputAsync("cpp", "-s HashTable", "Files/Strings.input");

    [Fact]
    public async Task Generate_CPlusPlusFromByteKeys_MatchesSnapshot() => await VerifyOutputAsync("cpp", "-k Byte", "Files/Integers.input");

    [Fact]
    public async Task Generate_CPlusPlusFromStrings_MatchesSnapshot() => await VerifyOutputAsync("cpp", "Files/Strings.input");

    [Fact]
    public async Task Generate_CSharpHashTableFromStrings_MatchesSnapshot() => await VerifyOutputAsync("csharp", "-s HashTable", "Files/Strings.input");

    [Fact]
    public async Task Generate_CSharpFromByteKeys_MatchesSnapshot() => await VerifyOutputAsync("csharp", "-k Byte", "Files/Integers.input");

    [Fact]
    public async Task Generate_CSharpFromStrings_MatchesSnapshot() => await VerifyOutputAsync("csharp", "Files/Strings.input");

    [Fact]
    public async Task Generate_PythonCythonVariant_MatchesSnapshot() => await VerifyOutputAsync("python", "--variant=cython", "Files/Strings.input");

    [Fact]
    public async Task Generate_PythonHashTableFromStrings_MatchesSnapshot() => await VerifyOutputAsync("python", "-s HashTable", "Files/Strings.input");

    [Fact]
    public async Task Generate_PythonFromByteKeys_MatchesSnapshot() => await VerifyOutputAsync("python", "-k Byte", "Files/Integers.input");

    [Fact]
    public async Task Generate_PythonFromStrings_MatchesSnapshot() => await VerifyOutputAsync("python", "Files/Strings.input");

    [Fact]
    public async Task Generate_RustHashTableFromStrings_MatchesSnapshot() => await VerifyOutputAsync("rust", "-s HashTable", "Files/Strings.input");

    [Fact]
    public async Task Generate_RustFromByteKeys_MatchesSnapshot() => await VerifyOutputAsync("rust", "-k Byte", "Files/Integers.input");

    [Fact]
    public async Task Generate_RustFromStrings_MatchesSnapshot() => await VerifyOutputAsync("rust", "Files/Strings.input");

    private static async Task VerifyOutputAsync(params string[] args)
    {
        string sanitizedFileName = string.Join('_', args);

        foreach (char invalidChar in Path.GetInvalidFileNameChars())
            sanitizedFileName = sanitizedFileName.Replace(invalidChar, '_');

        (string output, string error) = await RunAsync(args);
        await Verify((output, error))
              .UseFileName(sanitizedFileName)
              .UseDirectory("CommandOutputs");
    }
}