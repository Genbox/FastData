using System.Windows.Input;

namespace Genbox.FastData.Analyzer.UI.Shell;

/// <summary>A recent file on the start screen. The commands take this row as their parameter.</summary>
internal sealed record RecentFileViewModel(string FilePath, ICommand OpenCommand, ICommand RemoveCommand)
{
    public string FileName => Path.GetFileName(FilePath);
    public string Directory => Path.GetDirectoryName(FilePath) ?? string.Empty;
}