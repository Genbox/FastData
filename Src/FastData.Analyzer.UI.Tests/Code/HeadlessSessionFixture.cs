using System.Diagnostics.CodeAnalysis;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Genbox.FastData.Analyzer.UI.Tests.Code;
using LiveChartsCore;
using LiveChartsCore.SkiaSharpView;

[assembly: AssemblyFixture(typeof(HeadlessSessionFixture))]

namespace Genbox.FastData.Analyzer.UI.Tests.Code;

/// <summary>One headless Avalonia application per test run; Avalonia can only be initialized once per process.</summary>
[SuppressMessage("Design", "CA1515:Consider making public types internal", Justification = "xUnit injects this fixture through public test class constructors.")]
public sealed class HeadlessSessionFixture : IAsyncDisposable
{
    public HeadlessSessionFixture()
    {
        // The static constructors of LiveCharts series and axes configure LiveCharts without a lock. Tests that create
        // them in parallel can corrupt its dictionaries, and a failed type initializer then fails every later test.
        LiveCharts.Configure(settings => settings.UseDefaults());
        Session = HeadlessUnitTestSession.StartNew(typeof(HeadlessAppBuilder));
    }

    public HeadlessUnitTestSession Session { get; }

    public ValueTask DisposeAsync() => Session.DisposeAsync();

    /// <summary>Runs <paramref name="test" /> on the UI thread.</summary>
    public Task RunAsync(Func<Task> test) => Session.Dispatch(async () =>
    {
        await test();
        return true;
    }, TestContext.Current.CancellationToken);

    /// <summary>Shows <paramref name="window" /> and gives it keyboard focus so window key bindings receive key presses.</summary>
    internal static void ShowFocused(Window window)
    {
        window.Show();
        window.Activate();
        window.Focus();
        Dispatcher.UIThread.RunJobs();
    }

    internal static T FindNamed<T>(Visual root, string name) where T : Control => root.GetVisualDescendants().OfType<T>().FirstOrDefault(control => control.Name == name) ?? throw new InvalidOperationException($"No {typeof(T).Name} named '{name}' is in the visual tree.");

    /// <summary>Clicks the center of <paramref name="control" /> with real pointer input.</summary>
    internal static void Click(Window window, Control control)
    {
        window.UpdateLayout();
        Point localCenter = new Point(control.Bounds.Width / 2, control.Bounds.Height / 2);
        Point center = control.TranslatePoint(localCenter, window) ?? throw new InvalidOperationException($"{control} is not in the window.");
        window.MouseMove(center);
        window.MouseDown(center, MouseButton.Left);
        window.MouseUp(center, MouseButton.Left);
        Dispatcher.UIThread.RunJobs();
    }
}