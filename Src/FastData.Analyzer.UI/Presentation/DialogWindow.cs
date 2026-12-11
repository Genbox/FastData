using Avalonia.Controls;

namespace Genbox.FastData.Analyzer.UI.Presentation;

/// <summary>A window whose <see cref="DialogViewModel" /> decides when it closes.</summary>
internal class DialogWindow : Window
{
    private DialogViewModel? _viewModel;

    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);
        Observe(DataContext as DialogViewModel);
    }

    // View models can outlive their window, so the window stops observing when it closes.
    protected override void OnClosed(EventArgs e)
    {
        Observe(null);
        base.OnClosed(e);
    }

    private void Observe(DialogViewModel? viewModel)
    {
        if (_viewModel != null)
            _viewModel.CloseRequested -= OnCloseRequested;

        _viewModel = viewModel;

        if (_viewModel != null)
            _viewModel.CloseRequested += OnCloseRequested;
    }

    private void OnCloseRequested(object? sender, EventArgs e) => Close();
}