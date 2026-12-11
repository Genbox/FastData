namespace Genbox.FastData.Analyzer.UI.Shell;

internal sealed record ShellStatus(string Message, string Detail = "", bool IsBusy = false, double? Progress = null)
{
    public bool HasDetails => !string.IsNullOrWhiteSpace(Detail);
    public bool HasProgress => Progress.HasValue;
    public double ProgressValue => Progress ?? 0.0d;
}