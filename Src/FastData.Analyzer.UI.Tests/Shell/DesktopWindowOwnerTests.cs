using Avalonia.Controls;
using Genbox.FastData.Analyzer.UI.Shell;
using Genbox.FastData.Analyzer.UI.Tests.Code;
using static Genbox.FastData.Analyzer.UI.Tests.Code.HeadlessSessionFixture;

namespace Genbox.FastData.Analyzer.UI.Tests.Shell;

[Collection(HeadlessCollection.Name)]
public class DesktopWindowOwnerTests(HeadlessSessionFixture fixture)
{
    [Fact]
    public Task Select_ActiveAndInactiveWindows_PrefersActiveThenMainWindow() => fixture.RunAsync(() =>
    {
        Window main = new Window();
        Window dialog = new Window();

        try
        {
            ShowFocused(main);
            ShowFocused(dialog);
            Assert.True(dialog.IsActive);
            Assert.Same(dialog, DesktopWindowOwner.Select([main, dialog], main));

            dialog.Close();
            ShowFocused(main);
            Assert.Same(main, DesktopWindowOwner.Select([main], main));

            // Nothing active, as when the app is in the background: the main window owns new windows.
            Window inactive = new Window();
            Assert.Same(main, DesktopWindowOwner.Select([inactive], main));
        }
        finally
        {
            main.Close();
        }

        return Task.CompletedTask;
    });
}