using Avalonia;
using Genbox.FastData.Analyzer.UI.Settings;
using Genbox.FastData.Analyzer.UI.Tests.Code;

namespace Genbox.FastData.Analyzer.UI.Tests.Settings;

public class AppPreferencesServiceTests
{
    [Fact]
    public async Task Load_SavedSettings_ReturnsSameSettings()
    {
        string directoryPath = Path.Combine(Path.GetTempPath(), $"fastdata-analyzer-settings-{Guid.NewGuid():N}");
        string settingsPath = Path.Combine(directoryPath, "settings.json");

        try
        {
            LocalJsonAppSettingsStore store = new LocalJsonAppSettingsStore(settingsPath);

            await store.SaveAsync(new AppSettings { Theme = AppTheme.Dark, IsNavCollapsed = true }, TestContext.Current.CancellationToken);
            AppSettings settings = store.Load();

            Assert.Equal(AppTheme.Dark, settings.Theme);
            Assert.True(settings.IsNavCollapsed);
        }
        finally
        {
            if (Directory.Exists(directoryPath))
                Directory.Delete(directoryPath, true);
        }
    }

    [Fact]
    public async Task AddRecentFileAsync_RepeatedFiles_KeepsNewestDistinctFilesWithinLimit()
    {
        RecordingSettingsStore store = new RecordingSettingsStore();
        using AppPreferencesService service = new AppPreferencesService(new Application(), store);
        service.Initialize();

        for (int i = 0; i < AppPreferencesService.MaxRecentFiles + 2; i++)
            await service.AddRecentFileAsync(Path.Combine(Path.GetTempPath(), $"file-{i}.txt"), TestContext.Current.CancellationToken);

        await service.AddRecentFileAsync(Path.Combine(Path.GetTempPath(), "FILE-5.txt"), TestContext.Current.CancellationToken);

        Assert.Equal(AppPreferencesService.MaxRecentFiles, service.RecentFiles.Count);
        Assert.Equal("FILE-5.txt", Path.GetFileName(service.RecentFiles[0]));
        Assert.Single(service.RecentFiles, static path => Path.GetFileName(path).Equals("file-5.txt", StringComparison.OrdinalIgnoreCase));
        Assert.Equal(service.RecentFiles, store.Saved!.RecentFiles);

        await service.RemoveRecentFileAsync(service.RecentFiles[0], TestContext.Current.CancellationToken);

        Assert.DoesNotContain(service.RecentFiles, static path => Path.GetFileName(path).Equals("file-5.txt", StringComparison.OrdinalIgnoreCase));
        Assert.Equal(service.RecentFiles, store.Saved.RecentFiles);
    }

    [Fact]
    public async Task SetPreference_OtherPreferencesSaved_KeepsOtherPreferences()
    {
        WindowPlacement loadedPlacement = new WindowPlacement(10, 20, 900, 600, false);
        RecordingSettingsStore store = new RecordingSettingsStore(new AppSettings { Theme = AppTheme.Dark, Window = loadedPlacement });
        using AppPreferencesService service = new AppPreferencesService(new Application(), store);
        service.Initialize();
        Assert.Equal(loadedPlacement, service.WindowPlacement);

        WindowPlacement placement = new WindowPlacement(1, 2, 1024, 768, true);
        await service.SetWindowPlacementAsync(placement, TestContext.Current.CancellationToken);
        Assert.Equal(AppTheme.Dark, store.Saved!.Theme);
        Assert.Equal(placement, store.Saved.Window);

        string recentFile = Path.Combine(Path.GetTempPath(), "recent.txt");
        await service.AddRecentFileAsync(recentFile, TestContext.Current.CancellationToken);
        await service.SetNavCollapsedAsync(true, TestContext.Current.CancellationToken);

        Assert.True(store.Saved.IsNavCollapsed);
        Assert.Equal(AppTheme.Dark, store.Saved.Theme);
        Assert.Equal(placement, store.Saved.Window);
        Assert.Equal([recentFile], store.Saved.RecentFiles);
    }
}