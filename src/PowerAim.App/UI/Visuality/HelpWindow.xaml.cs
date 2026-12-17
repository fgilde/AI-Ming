using System.Linq;
using System.Windows;

namespace PowerAim.UI.Visuality;

/// <summary>
///     Non-modal pop-out window for the embedded documentation viewer (<see cref="PowerAim.UI.UILibrary.HelpPanel"/>).
///     Lets the user keep the docs visible while doing other things in PowerAim — same pattern as
///     <see cref="GamepadTesterWindow"/>. Static <see cref="Current"/> handle prevents stacking
///     duplicate windows from repeated pop-out clicks.
/// </summary>
public partial class HelpWindow : Window
{
    public static HelpWindow? Current { get; private set; }

    /// <summary>Opens the docs at a given page, reusing the window if it is already open.</summary>
    public static void ShowAt(string url)
    {
        var window = Current ?? new HelpWindow();
        window.FollowMainWindowTopmost();
        window.Panel.Navigate(url);
        window.Show();
        window.Activate();
    }

    // With "always on top" on, the main window would otherwise cover the docs the moment they open.
    private void FollowMainWindowTopmost() =>
        Topmost = Application.Current?.Windows.OfType<PowerAim.MainWindow>().FirstOrDefault()?.Topmost == true;

    public HelpWindow()
    {
        InitializeComponent();
        // The panel hides its own Back + PopOut buttons when inside a stand-alone window so the
        // toolbar matches what makes sense in this context (window has its own close + restore).
        Panel.IsHostedInWindow = true;
        Current = this;
        FollowMainWindowTopmost();
        Closed += (_, _) => { if (ReferenceEquals(Current, this)) Current = null; };
    }
}
