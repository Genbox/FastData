using System.Security;
using Avalonia;
using Avalonia.Styling;
using CommunityToolkit.Mvvm.ComponentModel;

namespace Genbox.FastData.Analyzer.UI.Settings;

/// <summary>Applies the theme and owns the persisted preferences (theme, sidebar state, recent files, window placement and the Settings dialog's defaults), saving them together.</summary>
internal sealed partial class AppPreferencesService : ObservableObject, IDisposable
{
    internal const int MaxRecentFiles = 8;
    private readonly Application _application;
    private readonly SemaphoreSlim _saveLock = new SemaphoreSlim(1, 1);
    private readonly IAppSettingsStore _settingsStore;

    public AppPreferencesService(Application application, IAppSettingsStore settingsStore)
    {
        _application = application;
        _settingsStore = settingsStore;
        _application.ActualThemeVariantChanged += OnActualThemeVariantChanged;
    }

    [ObservableProperty]
    public partial AppTheme CurrentTheme { get; private set; } = AppTheme.System;

    [ObservableProperty]
    public partial bool IsDarkTheme { get; private set; }

    [ObservableProperty]
    public partial bool IsNavCollapsed { get; private set; }

    /// <summary>Most recently analyzed files, newest first.</summary>
    [ObservableProperty]
    public partial IReadOnlyList<string> RecentFiles { get; private set; } = [];

    public WindowPlacement? WindowPlacement { get; private set; }

    public UserDefaults UserDefaults { get; private set; } = new UserDefaults();

    public void Dispose()
    {
        _application.ActualThemeVariantChanged -= OnActualThemeVariantChanged;
        _saveLock.Dispose();
    }

    public void Initialize()
    {
        AppSettings settings = _settingsStore.Load();
        IsNavCollapsed = settings.IsNavCollapsed;
        RecentFiles = settings.RecentFiles.Take(MaxRecentFiles).ToArray();
        WindowPlacement = settings.Window is { Width: > 0, Height: > 0 } window ? window : null;
        UserDefaults = settings.Defaults ?? new UserDefaults();
        ApplyTheme(settings.Theme);
    }

    public Task<bool> SetThemeAsync(AppTheme theme, CancellationToken token = default)
    {
        ApplyTheme(theme);
        return SaveAsync(token);
    }

    public Task<bool> SetUserDefaultsAsync(UserDefaults defaults, CancellationToken token = default)
    {
        ArgumentNullException.ThrowIfNull(defaults);
        UserDefaults = defaults;
        return SaveAsync(token);
    }

    public Task<bool> SetNavCollapsedAsync(bool collapsed, CancellationToken token = default)
    {
        IsNavCollapsed = collapsed;
        return SaveAsync(token);
    }

    /// <summary>Moves <paramref name="filePath" /> to the top of the recent files, dropping the oldest beyond the limit.</summary>
    public Task<bool> AddRecentFileAsync(string filePath, CancellationToken token = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(filePath);
        string fullPath = Path.GetFullPath(filePath);
        RecentFiles = RecentFiles.Where(path => !string.Equals(path, fullPath, StringComparison.OrdinalIgnoreCase)).Prepend(fullPath).Take(MaxRecentFiles).ToArray();
        return SaveAsync(token);
    }

    public Task<bool> RemoveRecentFileAsync(string filePath, CancellationToken token = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(filePath);
        RecentFiles = RecentFiles.Where(path => !string.Equals(path, filePath, StringComparison.OrdinalIgnoreCase)).ToArray();
        return SaveAsync(token);
    }

    public Task<bool> SetWindowPlacementAsync(WindowPlacement placement, CancellationToken token = default)
    {
        ArgumentNullException.ThrowIfNull(placement);
        WindowPlacement = placement;
        return SaveAsync(token);
    }

    private async Task<bool> SaveAsync(CancellationToken token)
    {
        // Snapshot every preference so saving one never discards the others.
        AppSettings settings = new AppSettings { Theme = CurrentTheme, IsNavCollapsed = IsNavCollapsed, RecentFiles = RecentFiles.ToArray(), Window = WindowPlacement, Defaults = UserDefaults };
        await _saveLock.WaitAsync(token).ConfigureAwait(false);

        try
        {
            await _settingsStore.SaveAsync(settings, token).ConfigureAwait(false);
            return true;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or SecurityException)
        {
            return false;
        }
        finally
        {
            _saveLock.Release();
        }
    }

    private void ApplyTheme(AppTheme theme)
    {
        _application.RequestedThemeVariant = theme switch
        {
            AppTheme.System => ThemeVariant.Default,
            AppTheme.Light => ThemeVariant.Light,
            AppTheme.Dark => ThemeVariant.Dark,
            _ => throw new ArgumentOutOfRangeException(nameof(theme), theme, "The theme must be System, Light, or Dark.")
        };

        IsDarkTheme = theme == AppTheme.Dark || (theme == AppTheme.System && _application.ActualThemeVariant == ThemeVariant.Dark);
        CurrentTheme = theme;
    }

    private void OnActualThemeVariantChanged(object? sender, EventArgs e)
    {
        if (CurrentTheme == AppTheme.System)
            IsDarkTheme = _application.ActualThemeVariant == ThemeVariant.Dark;
    }
}