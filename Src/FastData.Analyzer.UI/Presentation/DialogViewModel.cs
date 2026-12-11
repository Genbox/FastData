using CommunityToolkit.Mvvm.Input;
using Genbox.FastData.Analyzer.UI.Presentation.Validation;

namespace Genbox.FastData.Analyzer.UI.Presentation;

/// <summary>A view model shown in a <see cref="DialogWindow" />. The window closes when the view model raises <see cref="CloseRequested" />.</summary>
internal abstract partial class DialogViewModel : ValidatingViewModel
{
    public event EventHandler? CloseRequested;

    /// <summary>Closes the dialog without doing anything else, as Close and Cancel buttons do.</summary>
    [RelayCommand]
    private void Close() => RequestClose();

    protected void RequestClose() => CloseRequested?.Invoke(this, EventArgs.Empty);
}