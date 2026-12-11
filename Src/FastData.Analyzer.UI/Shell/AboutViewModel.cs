using System.Reflection;
using System.Runtime.InteropServices;
using Genbox.FastData.Analyzer.UI.Presentation;

namespace Genbox.FastData.Analyzer.UI.Shell;

/// <summary>Product, version and license information shown in the About dialog.</summary>
internal sealed class AboutViewModel : DialogViewModel
{
    private static readonly Assembly ProductAssembly = typeof(AboutViewModel).Assembly;

    public static string Product => "FastData Analyzer";
    public static string Description => "Explore a dataset's structure and find the fastest FastData lookup structure for it.";

    /// <summary>The product version, with the commit shortened.</summary>
    public static string Version { get; } = FormatVersion(ProductAssembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion ?? ProductAssembly.GetName().Version?.ToString() ?? "unknown");

    public static string VersionText => $"Version {Version}";
    public static string Copyright { get; } = ProductAssembly.GetCustomAttribute<AssemblyCopyrightAttribute>()?.Copyright ?? string.Empty;
    public static string License => "Released under the MIT license.";
    public static string RuntimeText => $".NET {Environment.Version} · {RuntimeInformation.OSDescription}";

    public IReadOnlyList<ThirdPartyNotice> Notices { get; } =
    [
        new ThirdPartyNotice("IBM Plex Sans", "Font", "SIL Open Font License 1.1"),
        new ThirdPartyNotice("JetBrains Mono", "Font", "SIL Open Font License 1.1"),
        new ThirdPartyNotice("Avalonia", "UI framework", "MIT"),
        new ThirdPartyNotice("AvaloniaEdit", "Code viewer", "MIT"),
        new ThirdPartyNotice("TextMateSharp", "Syntax highlighting", "MIT"),
        new ThirdPartyNotice("LiveCharts2", "Charts", "MIT"),
        new ThirdPartyNotice("SkiaSharp", "Rendering", "MIT"),
        new ThirdPartyNotice("CommunityToolkit.Mvvm", "MVVM helpers", "MIT")
    ];

    /// <summary>Shortens "1.0.0+&lt;commit hash&gt;" to "1.0.0 (abc1234)".</summary>
    internal static string FormatVersion(string version)
    {
        int plus = version.IndexOf('+', StringComparison.Ordinal);

        if (plus < 0)
            return version;

        string commit = version[(plus + 1)..];
        return $"{version[..plus]} ({(commit.Length > 7 ? commit[..7] : commit)})";
    }
}