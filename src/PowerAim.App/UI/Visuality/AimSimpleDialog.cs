using System.Windows;
using System.Windows.Controls;
using PowerAim.Config;
using PowerAim.Extensions;
using PowerAim.UI.UILibrary;

namespace PowerAim.UI.Visuality;

/// <summary>Asks the few things a good aim profile depends on and builds it (<see cref="AimSimpleSetup"/>).</summary>
public static class AimSimpleDialog
{
    /// <returns>The new profile, or null when cancelled. Accepted recommendations are already applied.</returns>
    public static AimProfile? Show(Window? owner)
    {
        var config = AppConfig.Current;
        var device = SimpleSetupDialog.CurrentDevice();
        var target = SimpleAimTarget.Head;
        var feel = SimpleAimFeel.Natural;

        var panel = new StackPanel { Width = 460, Margin = new Thickness(0, 0, 0, 12) };
        panel.Children.Add(Text(Locale.AimSimpleIntro, 0.85));

        panel.AddDropdown(Locale.AimSimpleDevice, device, Enum.GetValues<SimpleAimDevice>(), v => device = v,
            toStringFn: v => v == SimpleAimDevice.Controller ? Locale.AimSimpleDeviceController : Locale.AimSimpleDeviceMouse);
        panel.AddDropdown(Locale.AimSimpleTarget, target, Enum.GetValues<SimpleAimTarget>(), v => target = v,
            toStringFn: v => v switch
            {
                SimpleAimTarget.Chest => Locale.AimSimpleTargetChest,
                SimpleAimTarget.Body => Locale.AimSimpleTargetBody,
                _ => Locale.AimSimpleTargetHead,
            });
        panel.AddDropdown(Locale.AimSimpleFeel, feel, Enum.GetValues<SimpleAimFeel>(), v => feel = v,
            toStringFn: v => v switch
            {
                SimpleAimFeel.Fast => Locale.AimSimpleFeelFast,
                SimpleAimFeel.Subtle => Locale.AimSimpleFeelSubtle,
                _ => Locale.AimSimpleFeelNatural,
            });

        // Settings outside the profile that the result depends on — offered, never changed silently.
        var sliders = config.SliderSettings;
        AToggle? confidence = null, fov = null;
        // The new profile starts from the confidence of the profile that is live now.
        double liveConfidence = config.AimSettings?.ActiveProfile?.MinConfidence ?? AI.DetectionConfidence.Default;
        if (liveConfidence < AimSimpleSetup.RecommendedMinConfidence || sliders.FOVSize > AimSimpleSetup.RecommendedMaxFov)
            panel.Children.Add(Text(Locale.AimSimpleRecommend, 1, 14));
        if (liveConfidence < AimSimpleSetup.RecommendedMinConfidence)
        {
            confidence = panel.AddToggle(string.Format(Locale.AimSimpleRecConfidence, liveConfidence, AimSimpleSetup.RecommendedMinConfidence));
            confidence.Checked = true;
            panel.Children.Add(Text(Locale.AimSimpleRecConfidenceWhy, 0.7));
        }
        if (sliders.FOVSize > AimSimpleSetup.RecommendedMaxFov)
        {
            fov = panel.AddToggle(string.Format(Locale.AimSimpleRecFov, sliders.FOVSize, AimSimpleSetup.RecommendedMaxFov));
            fov.Checked = true;
            panel.Children.Add(Text(Locale.AimSimpleRecFovWhy, 0.7));
        }

        var result = MessageDialog.Show("", Locale.AimSimpleTitle, MessageDialog.DialogButtons.OKCancel,
            MessageDialog.DialogIcon.None, owner, body: panel);
        if (result != MessageDialog.DialogResult.OK) return null;

        if (fov?.Checked == true) sliders.FOVSize = AimSimpleSetup.RecommendedMaxFov;

        var profile = new AimProfile();
        profile.CaptureFromGlobals(); // class rules, offsets and the rest start from what is live now
        AimSimpleSetup.Build(profile, device, target, feel);
        profile.MinConfidence = confidence?.Checked == true ? AimSimpleSetup.RecommendedMinConfidence : liveConfidence;
        profile.Name = string.Format(Locale.AimSimpleProfileName, target switch
        {
            SimpleAimTarget.Chest => Locale.AimSimpleTargetChest,
            SimpleAimTarget.Body => Locale.AimSimpleTargetBody,
            _ => Locale.AimSimpleTargetHead,
        });
        return profile;
    }

    private static TextBlock Text(string text, double opacity, double topMargin = 0)
    {
        var block = new TextBlock
        {
            Text = text,
            TextWrapping = TextWrapping.Wrap,
            Opacity = opacity,
            FontSize = 12,
            Margin = new Thickness(2, topMargin, 2, 8),
        };
        block.SetResourceReference(TextBlock.ForegroundProperty, "FluentTextPrimary");
        return block;
    }
}
