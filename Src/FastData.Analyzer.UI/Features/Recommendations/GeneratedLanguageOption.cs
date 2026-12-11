using Genbox.FastData.Analyzer.UI.Benchmarking;

namespace Genbox.FastData.Analyzer.UI.Features.Recommendations;

/// <param name="Extension">The suggested file extension.</param>
/// <param name="GrammarExtension">The extension that selects the syntax-highlighting grammar.</param>
internal sealed record GeneratedLanguageOption(string Name, string Extension, string GrammarExtension)
{
    internal GeneratedLanguage Language { get; init; }

    public override string ToString() => Name;
}