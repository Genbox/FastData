namespace Genbox.FastData.Analyzer.UI.Features.AnalyzeFile;

/// <summary>One raw line of the file preview. Blank lines and lines starting with '#' are skipped by the importer.</summary>
internal sealed record FilePreviewLine(string Number, string Text)
{
    public bool IsSkipped => Text.Length == 0 || Text[0] == '#';
    public string SkippedText => Text.Length == 0 ? "blank · skipped" : "comment · skipped";
}