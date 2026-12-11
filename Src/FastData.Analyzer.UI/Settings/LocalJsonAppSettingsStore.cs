using System.Security;
using System.Text.Json;
using System.Text.Json.Serialization;
using Genbox.FastData.Analyzer.UI.Composition;

namespace Genbox.FastData.Analyzer.UI.Settings;

/// <summary>Stores the user's UI preferences. A missing or unreadable file falls back to defaults, since losing it only resets preferences.</summary>
internal sealed class LocalJsonAppSettingsStore(string settingsPath) : IAppSettingsStore
{
    private static readonly JsonSerializerOptions SerializerOptions = new JsonSerializerOptions
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        WriteIndented = true,
        Converters = { new JsonStringEnumConverter<AppTheme>(JsonNamingPolicy.CamelCase, false) }
    };

    public LocalJsonAppSettingsStore()
        : this(AnalyzerPaths.SettingsFile) {}

    public AppSettings Load()
    {
        try
        {
            AppSettings? settings = JsonSerializer.Deserialize<AppSettings>(File.ReadAllText(settingsPath), SerializerOptions);
            return settings ?? new AppSettings();
        }
        catch (Exception exception) when (exception is JsonException or IOException or UnauthorizedAccessException or SecurityException)
        {
            return new AppSettings();
        }
    }

    public async Task SaveAsync(AppSettings settings, CancellationToken token = default)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(settingsPath))!);
        await File.WriteAllTextAsync(settingsPath, JsonSerializer.Serialize(settings, SerializerOptions), token).ConfigureAwait(false);
    }
}