using Genbox.FastData.Analyzer.UI.Presentation;

namespace Genbox.FastData.Analyzer.UI.Settings;

internal partial class SettingsWindow : DialogWindow
{
    public SettingsWindow()
    {
        InitializeComponent();
    }

    protected override void OnOpened(EventArgs e)
    {
        // The working area is in physical pixels; window dimensions use device-independent pixels.
        if (Screens.ScreenFromWindow(this) is {} screen)
            Height = Math.Min(Height, Math.Max(MinHeight, (screen.WorkingArea.Height / screen.Scaling) - 48.0d));

        base.OnOpened(e);
    }
}