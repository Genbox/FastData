using Genbox.FastData.Analyzer.UI.Settings;

namespace Genbox.FastData.Analyzer.UI.Tests.Code;

/// <summary>Loads fixed settings and records the most recent save.</summary>
internal sealed class RecordingSettingsStore(AppSettings? initial = null) : IAppSettingsStore
{
    private readonly AppSettings _initial = initial ?? new AppSettings();

    public AppSettings? Saved { get; private set; }

    public AppSettings Load() => _initial;

    public Task SaveAsync(AppSettings settings, CancellationToken token = default)
    {
        token.ThrowIfCancellationRequested();
        Saved = settings;
        return Task.CompletedTask;
    }
}