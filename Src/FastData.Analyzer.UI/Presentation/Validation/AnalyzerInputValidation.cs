using Genbox.FastData.Analyzer.UI.Analysis;

namespace Genbox.FastData.Analyzer.UI.Presentation.Validation;

internal static class AnalyzerInputValidation
{
    public static bool TryValidateWholeNumber(decimal? value, int minimum, int maximum, string name, out int result, out string error)
    {
        result = 0;

        if (!value.HasValue)
        {
            error = name + " is required.";
            return false;
        }

        if (decimal.Truncate(value.Value) != value.Value)
        {
            error = name + " must be a whole number.";
            return false;
        }

        if (value.Value < minimum || value.Value > maximum)
        {
            error = $"{name} must be between {minimum.ToInvariant("N0")} and {maximum.ToInvariant("N0")}.";
            return false;
        }

        result = decimal.ToInt32(value.Value);
        error = string.Empty;
        return true;
    }
}