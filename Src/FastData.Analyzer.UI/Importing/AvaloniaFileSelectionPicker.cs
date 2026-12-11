using Avalonia.Platform.Storage;
using Genbox.FastData.Analyzer.UI.Features.AnalyzeFile;
using Genbox.FastData.Analyzer.UI.Shell;

namespace Genbox.FastData.Analyzer.UI.Importing;

internal sealed class AvaloniaFileSelectionPicker : IFileSelectionPicker
{
    private static readonly FilePickerFileType DatasetFiles = new FilePickerFileType("Dataset files")
    {
        Patterns = ["*.txt", "*.dat", "*.data"]
    };

    public async Task<string?> PickFileAsync(CancellationToken token = default)
    {
        IReadOnlyList<IStorageFile> files = await DesktopWindowOwner.Current.StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = "Select Dataset",
            AllowMultiple = false,
            FileTypeFilter = [DatasetFiles, FilePickerFileTypes.TextPlain, FilePickerFileTypes.All]
        }).ConfigureAwait(true);

        try
        {
            token.ThrowIfCancellationRequested();

            if (files.Count != 1)
                return null;

            Uri path = files[0].Path;
            return path.IsFile ? path.LocalPath : null;
        }
        finally
        {
            foreach (IStorageFile file in files)
                file.Dispose();
        }
    }
}