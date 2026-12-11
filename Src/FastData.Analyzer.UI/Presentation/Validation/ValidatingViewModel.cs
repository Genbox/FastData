using CommunityToolkit.Mvvm.ComponentModel;

namespace Genbox.FastData.Analyzer.UI.Presentation.Validation;

/// <summary>A view model whose inputs report errors through <see cref="System.ComponentModel.INotifyDataErrorInfo" />; Avalonia shows them on the bound control.</summary>
/// <remarks>
/// Each input is validated by its attributes when it changes. An input that is disabled or does not apply clears its errors instead,
/// so a field the user cannot edit never blocks them.
/// </remarks>
internal abstract class ValidatingViewModel : ObservableValidator
{
    /// <summary>Validates <paramref name="value" /> against the attributes on <paramref name="propertyName" /> when <paramref name="applies" />, and clears its errors otherwise.</summary>
    protected void ValidateIf(bool applies, object? value, string propertyName)
    {
        if (applies)
            ValidateProperty(value, propertyName);
        else
            ClearErrors(propertyName);
    }
}