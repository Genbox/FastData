using System.ComponentModel.DataAnnotations;

namespace Genbox.FastData.Analyzer.UI.Presentation.Validation;

/// <summary>Requires a whole number between <see cref="Minimum" /> and <see cref="Maximum" />; <see cref="FieldName" /> starts the message.</summary>
[AttributeUsage(AttributeTargets.Property)]
internal sealed class WholeNumberRangeAttribute(int minimum, int maximum, string fieldName) : ValidationAttribute
{
    public int Minimum { get; } = minimum;
    public int Maximum { get; } = maximum;
    public string FieldName { get; } = fieldName;

    protected override ValidationResult? IsValid(object? value, ValidationContext validationContext)
    {
        ArgumentNullException.ThrowIfNull(validationContext);

        if (AnalyzerInputValidation.TryValidateWholeNumber(value as decimal?, Minimum, Maximum, FieldName, out _, out string error))
            return ValidationResult.Success;

        return new ValidationResult(error, validationContext.MemberName is {} member ? [member] : null);
    }
}