using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using Genbox.FastData.Analyzer.UI.Analysis;
using Genbox.FastData.Analyzer.UI.Benchmarking;
using Genbox.FastData.Analyzer.UI.Presentation;
using Genbox.FastData.Enums;

namespace Genbox.FastData.Analyzer.UI.Features.Recommendations;

/// <summary>Shows the source FastData generates for one structure, loading each language on first view.</summary>
internal sealed partial class GeneratedCodeViewModel : DialogViewModel, IDisposable
{
    private const string CopyLabel = "Copy";

    private static readonly GeneratedLanguageOption[] _languages =
    [
        new GeneratedLanguageOption("C#", "cs", ".cs") { Language = GeneratedLanguage.CSharp },
        new GeneratedLanguageOption("C++", "h", ".cpp") { Language = GeneratedLanguage.CPlusPlus },
        new GeneratedLanguageOption("Rust", "rs", ".rs") { Language = GeneratedLanguage.Rust }
    ];
    private readonly Dictionary<GeneratedLanguage, GeneratedFastDataSource> _cache = new Dictionary<GeneratedLanguage, GeneratedFastDataSource>();
    private readonly Func<GeneratedLanguage, CancellationToken, Task<GeneratedFastDataSource>> _load;
    private readonly LatestOperation _loadOperations = new LatestOperation();
    private readonly StructureType _requested;

    internal GeneratedCodeViewModel(StructureType requested, Func<GeneratedLanguage, CancellationToken, Task<GeneratedFastDataSource>> load)
    {
        ArgumentNullException.ThrowIfNull(load);
        _requested = requested;
        _load = load;
    }

    internal Task LoadingTask { get; private set; } = Task.CompletedTask;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasError))]
    public partial string Error { get; set; } = string.Empty;

    /// <summary>Confirms a copy until the source changes.</summary>
    [ObservableProperty]
    public partial string CopyText { get; private set; } = CopyLabel;

    /// <summary>Why the last copy or save failed; cleared when the source changes.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasFileError))]
    public partial string FileError { get; set; } = string.Empty;

    [ObservableProperty]
    public partial bool IsLoading { get; set; }

    [ObservableProperty]
    public partial GeneratedLanguageOption SelectedLanguage { get; set; } = _languages[0];

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Source), nameof(HasSource), nameof(LineCountText), nameof(Title))]
    private partial GeneratedFastDataSource? Program { get; set; }

    public string Source => Program?.Source ?? string.Empty;
    public string Title => $"Generated code · {RecommendationRowViewModel.FormatStructure(Program?.Plan.ActualStructureId ?? _requested)}";
    public static IReadOnlyList<GeneratedLanguageOption> Languages => _languages;
    public bool HasSource => Source.Length > 0;
    public bool HasError => Error.Length > 0;
    public bool HasFileError => FileError.Length > 0;
    public string LineCountText => HasSource ? $"{(Source.AsSpan().Count('\n') + 1).ToInvariant("N0")} lines" : string.Empty;
    public string SuggestedFileName => $"{GeneratedSourceBuilder.ClassName}.{SelectedLanguage.Extension}";

    public void Dispose()
    {
        _loadOperations.Dispose();
        IsLoading = false;
    }

    internal void StartLoading() => LoadingTask = LoadSelectedAsync();

    internal void MarkCopied()
    {
        CopyText = "Copied";
        FileError = string.Empty;
    }

    partial void OnProgramChanged(GeneratedFastDataSource? value)
    {
        CopyText = CopyLabel;
        FileError = string.Empty;
    }

    /// <summary>Loads the selected language, canceling any previous request.</summary>
    [SuppressMessage("Correctness", "IDISP001:Dispose created", Justification = "LatestOperation.Complete disposes the request's token source after its work finishes.")]
    internal async Task LoadSelectedAsync()
    {
        GeneratedLanguage language = SelectedLanguage.Language;
        CancellationTokenSource operation = _loadOperations.Begin(CancellationToken.None);

        try
        {
            Error = string.Empty;
            if (!_cache.TryGetValue(language, out GeneratedFastDataSource? generated))
            {
                Program = null;
                IsLoading = true;
                generated = await _load(language, operation.Token).ConfigureAwait(true);
                operation.Token.ThrowIfCancellationRequested();
                if (!_loadOperations.IsCurrent(operation))
                    return;

                if (!generated.Plan.IsApplicable)
                    throw new InvalidOperationException(generated.Plan.InapplicableReason);
                _cache[language] = generated;
            }

            Program = generated;
        }
        catch (OperationCanceledException) when (operation.IsCancellationRequested)
        {
            // Another language was selected, or the window closed while the worker was generating.
        }
        catch (Exception exception)
        {
            if (_loadOperations.IsCurrent(operation))
                Error = string.Format(CultureInfo.InvariantCulture, "FastData could not generate {0} code: {1}", SelectedLanguage.Name, exception.Message);
        }
        finally
        {
            if (_loadOperations.Complete(operation))
                IsLoading = false;
        }
    }

    partial void OnSelectedLanguageChanged(GeneratedLanguageOption value)
    {
        OnPropertyChanged(nameof(SuggestedFileName));
        StartLoading();
    }
}