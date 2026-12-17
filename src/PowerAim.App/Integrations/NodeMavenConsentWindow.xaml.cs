#if NODEMAVEN
using System.Windows;
using System.Windows.Input;

namespace PowerAim.Integrations;

/// <summary>
/// The opt-in screen for NodeMaven bandwidth sharing, in the app's language and theme. NodeMaven's
/// rules for it: shown before the SDK does anything, accept and decline carry equal weight, nothing is
/// pre-selected, and their own text appears word for word. Escape, or closing the window, declines.
/// </summary>
public partial class NodeMavenConsentWindow : Window
{
    // Required word for word by the NodeMaven partner program; do not alter or translate.
    private const string RequiredWording =
        "NodeMaven will use a small amount of your device's available resources to download public " +
        "data from the Internet. Participation is optional but helps the team keep working on this " +
        "application full time. You can opt out at any time. Accepting indicates that you agree to " +
        "the licence and privacy policy.";

    private NodeMavenConsentWindow()
    {
        InitializeComponent();
        Title = Locale.NodeMavenConsentHeadline;
        HeadlineText.Text = Locale.NodeMavenConsentHeadline;
        IntroText.Text = Locale.NodeMavenConsentIntro;
        PointsList.ItemsSource = new[]
        {
            Locale.NodeMavenConsentPoint1, Locale.NodeMavenConsentPoint2, Locale.NodeMavenConsentPoint3,
        };
        RequiredCaption.Text = Locale.NodeMavenConsentRequiredCaption;
        RequiredText.Text = RequiredWording;
        AcceptButton.Content = Locale.NodeMavenConsentAccept;
        DeclineButton.Content = Locale.NodeMavenConsentDecline;
    }

    /// <summary>Shows the screen modally. True only if the user clicked accept.</summary>
    public static bool Ask(Window? owner)
    {
        var window = new NodeMavenConsentWindow();
        // A window that was never shown cannot own a dialog; then centre on the screen instead.
        if (owner is { IsLoaded: true })
        {
            window.Owner = owner;
        }
        else
        {
            window.WindowStartupLocation = WindowStartupLocation.CenterScreen;
            window.Topmost = true;
        }
        return window.ShowDialog() == true;
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (e.Key == Key.Escape) DialogResult = false;
    }

    private void Drag(object sender, MouseButtonEventArgs e)
    {
        if (e.ButtonState == MouseButtonState.Pressed) DragMove();
    }

    private void Accept_Click(object sender, RoutedEventArgs e) => DialogResult = true;
    private void Decline_Click(object sender, RoutedEventArgs e) => DialogResult = false;
}
#endif
