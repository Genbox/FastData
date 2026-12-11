using System.ComponentModel;
using System.Diagnostics.CodeAnalysis;
using System.Runtime.InteropServices;
using System.Security;
using System.Text;
using Avalonia.Input.Platform;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.Platform.Storage;
using Avalonia.Styling;
using AvaloniaEdit.TextMate;
using Genbox.FastData.Analyzer.UI.Presentation;
using TextMateSharp.Grammars;

namespace Genbox.FastData.Analyzer.UI.Features.Recommendations;

/// <summary>Shows generated source in a highlighted editor. The editor has no bindable text, so this window keeps it in step with the view model.</summary>
internal partial class GeneratedCodeWindow : DialogWindow
{
    private readonly RegistryOptions _registryOptions = new RegistryOptions(ThemeName.LightPlus);
    private TextMate.Installation? _highlighting;
    private GeneratedCodeViewModel? _viewModel;

    public GeneratedCodeWindow()
    {
        InitializeComponent();
        ActualThemeVariantChanged += OnViewerThemeChanged;
    }

    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);

        if (_viewModel != null)
            _viewModel.PropertyChanged -= OnViewerPropertyChanged;

        _viewModel = DataContext as GeneratedCodeViewModel;

        if (_viewModel != null)
            _viewModel.PropertyChanged += OnViewerPropertyChanged;

        UpdateSource();
    }

    protected override void OnOpened(EventArgs e)
    {
        base.OnOpened(e);
        _highlighting ??= sourceText.InstallTextMate(_registryOptions);
        UpdateHighlightingTheme();
        UpdateLanguage();
        _viewModel?.StartLoading();
    }

    [SuppressMessage("Correctness", "IDISP007:Don't dispose injected", Justification = "The window owns its view model's lifetime and cancels source loading when it closes.")]
    protected override void OnClosed(EventArgs e)
    {
        _highlighting?.Dispose();
        _highlighting = null;

        if (_viewModel != null)
        {
            _viewModel.PropertyChanged -= OnViewerPropertyChanged;
            _viewModel.Dispose();
        }

        base.OnClosed(e);
    }

    private void OnViewerPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(GeneratedCodeViewModel.SelectedLanguage))
            UpdateLanguage();
        else if (e.PropertyName == nameof(GeneratedCodeViewModel.Source))
        {
            UpdateSource();
            sourceText.ScrollToHome();
        }
    }

    private void UpdateSource()
    {
        // Replacing a whole program must not reuse TextMate's incremental token state from the previous source.
        _highlighting?.Dispose();
        _highlighting = null;
        sourceText.Text = _viewModel?.Source ?? string.Empty;

        if (IsVisible && sourceText.Text.Length > 0)
        {
            _highlighting = sourceText.InstallTextMate(_registryOptions);
            UpdateHighlightingTheme();
            UpdateLanguage();
        }
    }

    private void UpdateLanguage()
    {
        if (_highlighting == null || _viewModel == null)
            return;
        _highlighting.SetGrammar(_registryOptions.GetScopeByLanguageId(_registryOptions.GetLanguageByExtension(_viewModel.SelectedLanguage.GrammarExtension).Id));
    }

    private void OnViewerThemeChanged(object? sender, EventArgs e) => UpdateHighlightingTheme();

    private void UpdateHighlightingTheme()
    {
        if (_highlighting == null)
            return;
        _highlighting.SetTheme(_registryOptions.LoadTheme(ActualThemeVariant == ThemeVariant.Dark ? ThemeName.DarkPlus : ThemeName.LightPlus));
        if (_highlighting.TryGetThemeColor("editor.foreground", out string foreground))
            sourceText.Foreground = Brush.Parse(foreground);
        if (_highlighting.TryGetThemeColor("editor.background", out string background))
            sourceText.Background = Brush.Parse(background);
        if (_highlighting.TryGetThemeColor("editorLineNumber.foreground", out string lineNumber))
            sourceText.LineNumbersForeground = Brush.Parse(lineNumber);
    }

    [SuppressMessage("Usage", "VSTHRD100:Avoid async void methods", Justification = "Avalonia event handlers must return void; exceptions reach the dispatcher exactly as they would from a synchronous handler.")]
    private async void OnCopy(object? sender, RoutedEventArgs e)
    {
        if (Clipboard is not {} clipboard || _viewModel is not {} viewModel)
            return;

        try
        {
            await clipboard.SetTextAsync(viewModel.Source).ConfigureAwait(true);
            viewModel.MarkCopied();
        }
        catch (ExternalException exception)
        {
            // Another process can hold the system clipboard open.
            viewModel.FileError = $"Could not copy the code: {exception.Message}";
        }
    }

    [SuppressMessage("Usage", "VSTHRD100:Avoid async void methods", Justification = "Avalonia event handlers must return void; exceptions reach the dispatcher exactly as they would from a synchronous handler.")]
    private async void OnSave(object? sender, RoutedEventArgs e)
    {
        if (!StorageProvider.CanSave || _viewModel is not {} viewModel)
            return;

        using IStorageFile? file = await StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
        {
            Title = "Save generated code",
            SuggestedFileName = viewModel.SuggestedFileName
        }).ConfigureAwait(true);

        if (file == null)
            return;

        try
        {
            await using Stream stream = await file.OpenWriteAsync().ConfigureAwait(true);
            await using StreamWriter writer = new StreamWriter(stream, new UTF8Encoding(false));
            await writer.WriteAsync(viewModel.Source).ConfigureAwait(true);
            viewModel.FileError = string.Empty;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or SecurityException)
        {
            viewModel.FileError = $"Could not save {file.Name}: {exception.Message}";
        }
    }
}