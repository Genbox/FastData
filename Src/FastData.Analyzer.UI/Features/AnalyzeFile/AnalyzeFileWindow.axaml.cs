using System.Diagnostics.CodeAnalysis;
using Avalonia.Input;
using Avalonia.Platform.Storage;
using Genbox.FastData.Analyzer.UI.Presentation;

namespace Genbox.FastData.Analyzer.UI.Features.AnalyzeFile;

internal partial class AnalyzeFileWindow : DialogWindow
{
    public AnalyzeFileWindow()
    {
        InitializeComponent();
        AddHandler(DragDrop.DragOverEvent, OnDragOver);
        AddHandler(DragDrop.DropEvent, OnDrop);
    }

    private void OnDragOver(object? sender, DragEventArgs e) => e.DragEffects = DataContext is AnalyzeFileViewModel { IsBusy: false } && GetDroppedFilePath(e) != null ? DragDropEffects.Copy : DragDropEffects.None;

    [SuppressMessage("Usage", "VSTHRD100:Avoid async void methods", Justification = "Avalonia event handlers must return void; exceptions reach the dispatcher exactly as they would from a synchronous handler.")]
    private async void OnDrop(object? sender, DragEventArgs e)
    {
        if (DataContext is not AnalyzeFileViewModel { IsBusy: false } viewModel || GetDroppedFilePath(e) is not {} filePath)
            return;

        e.Handled = true;

        try
        {
            await viewModel.SelectFilePathAsync(filePath, CancellationToken.None).ConfigureAwait(true);
        }
        catch (OperationCanceledException)
        {
            // A newer selection or closing the dialog canceled this scan; the view model already reports it.
        }
    }

    private static string? GetDroppedFilePath(DragEventArgs e) => e.DataTransfer.TryGetFiles()?.FirstOrDefault()?.TryGetLocalPath();
}