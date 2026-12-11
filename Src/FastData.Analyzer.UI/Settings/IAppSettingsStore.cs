namespace Genbox.FastData.Analyzer.UI.Settings;

internal interface IAppSettingsStore
{
    AppSettings Load();
    Task SaveAsync(AppSettings settings, CancellationToken token = default);
}