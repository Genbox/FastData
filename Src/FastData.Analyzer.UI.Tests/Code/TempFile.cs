using System.Globalization;
using System.Text;

namespace Genbox.FastData.Analyzer.UI.Tests.Code;

/// <summary>A UTF-8 file without a byte-order mark in the temp directory, deleted on dispose.</summary>
internal sealed class TempFile : IDisposable
{
    private TempFile(string contents)
    {
        FilePath = Path.Combine(Path.GetTempPath(), $"fastdata-analyzer-ui-tests-{Guid.NewGuid():N}.txt");
        File.WriteAllText(FilePath, contents, new UTF8Encoding(false));
    }

    public string FilePath { get; }
    public string FileName => Path.GetFileName(FilePath);

    public void Dispose() => File.Delete(FilePath);

    public static TempFile Create(string contents) => new TempFile(contents);
    public static TempFile Create<T>(IEnumerable<T> lines) => new TempFile(string.Join('\n', lines.Select(static line => Convert.ToString(line, CultureInfo.InvariantCulture))));
}