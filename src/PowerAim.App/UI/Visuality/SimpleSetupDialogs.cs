using System.Windows;
using System.Windows.Controls;
using PowerAim.Config;
using PowerAim.Extensions;
using PowerAim.UI.UILibrary;

namespace PowerAim.UI.Visuality;

/// <summary>Building blocks of the "simple add" dialogs: a few questions, optional recommendations, OK / Cancel.</summary>
internal static class SimpleSetupDialog
{
    public static StackPanel Panel(string intro)
    {
        var panel = new StackPanel { Width = 460, Margin = new Thickness(0, 0, 0, 12) };
        panel.Children.Add(Text(intro, 0.85));
        return panel;
    }

    public static void Ask<T>(StackPanel panel, string question, T value, Action<T> set, Func<T, string> label) where T : struct, Enum
        => panel.AddDropdown(question, value, Enum.GetValues<T>(), set, toStringFn: label);

    /// <summary>A setting outside the new entry that it depends on — offered with its reason, never changed silently.</summary>
    public static AToggle Recommend(StackPanel panel, ref bool headerShown, string text, string why)
    {
        if (!headerShown) panel.Children.Add(Text(Locale.AimSimpleRecommend, 1, 14));
        headerShown = true;
        var toggle = panel.AddToggle(text);
        toggle.Checked = true;
        panel.Children.Add(Text(why, 0.7));
        return toggle;
    }

    public static bool Show(string title, StackPanel panel, Window? owner)
        => MessageDialog.Show("", title, MessageDialog.DialogButtons.OKCancel, MessageDialog.DialogIcon.None, owner, body: panel)
           == MessageDialog.DialogResult.OK;

    public static SimpleAimDevice CurrentDevice()
        => AppConfig.Current.DropdownState.MouseMovementMethod == MouseMovementMethod.Gamepad ? SimpleAimDevice.Controller : SimpleAimDevice.Mouse;

    public static string FeelLabel(SimpleAimFeel feel) => feel switch
    {
        SimpleAimFeel.Fast => Locale.AimSimpleFeelFast,
        SimpleAimFeel.Subtle => Locale.AimSimpleFeelSubtle,
        _ => Locale.AimSimpleFeelNatural,
    };

    public static TextBlock Text(string text, double opacity, double topMargin = 0)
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

public static class AntiRecoilSimpleDialog
{
    /// <returns>The new profile, or null when cancelled. The fire key and accepted recommendations are applied.</returns>
    public static AntiRecoilProfile? Show(Window? owner)
    {
        var config = AppConfig.Current;
        var device = SimpleSetupDialog.CurrentDevice();
        var method = SimpleRecoilMethod.Fixed;
        var strength = SimpleRecoilStrength.Medium;

        var panel = SimpleSetupDialog.Panel(Locale.RecoilSimpleIntro);
        SimpleSetupDialog.Ask(panel, Locale.RecoilSimpleDevice, device, v => device = v,
            v => v == SimpleAimDevice.Controller ? Locale.RecoilSimpleDeviceController : Locale.RecoilSimpleDeviceMouse);
        SimpleSetupDialog.Ask(panel, Locale.RecoilSimpleMethod, method, v => method = v,
            v => v == SimpleRecoilMethod.Automatic ? Locale.RecoilSimpleMethodAutomatic : Locale.RecoilSimpleMethodFixed);
        SimpleSetupDialog.Ask(panel, Locale.RecoilSimpleStrength, strength, v => strength = v, v => v switch
        {
            SimpleRecoilStrength.Light => Locale.RecoilSimpleStrengthLight,
            SimpleRecoilStrength.Strong => Locale.RecoilSimpleStrengthStrong,
            _ => Locale.RecoilSimpleStrengthMedium,
        });
        panel.Children.Add(SimpleSetupDialog.Text(Locale.RecoilSimpleTuneHint, 0.7));

        bool header = false;
        AToggle? master = config.ToggleState.AntiRecoil
            ? null
            : SimpleSetupDialog.Recommend(panel, ref header, Locale.RecoilSimpleRecMaster, Locale.RecoilSimpleRecMasterWhy);

        if (!SimpleSetupDialog.Show(Locale.RecoilSimpleTitle, panel, owner)) return null;

        config.BindingSettings.AntiRecoilKeybind = AntiRecoilSimpleSetup.FireKey(device);
        if (master?.Checked == true) config.ToggleState.AntiRecoil = true;

        var profile = AntiRecoilSimpleSetup.Build(new AntiRecoilProfile(), method, strength);
        profile.Name = string.Format(Locale.AimSimpleProfileName,
            method == SimpleRecoilMethod.Automatic ? Locale.RecoilSimpleNameAutomatic : Locale.RecoilSimpleNameFixed);
        return profile;
    }
}

public static class TriggerSimpleDialog
{
    /// <returns>The new trigger, or null when cancelled.</returns>
    public static ActionTrigger? Show(Window? owner)
    {
        var config = AppConfig.Current;
        var kind = SimpleTriggerKind.ShootHead;
        var when = SimpleTriggerWhen.WhileAiming;
        var fire = SimpleTriggerFire.Tap;
        var feel = SimpleAimFeel.Natural;

        string KindLabel(SimpleTriggerKind k) => k switch
        {
            SimpleTriggerKind.ShootBody => Locale.TriggerSimpleKindBody,
            SimpleTriggerKind.Ping => Locale.TriggerSimpleKindPing,
            _ => Locale.TriggerSimpleKindHead,
        };

        var panel = SimpleSetupDialog.Panel(Locale.TriggerSimpleIntro);
        SimpleSetupDialog.Ask(panel, Locale.TriggerSimpleKind, kind, v => kind = v, KindLabel);
        SimpleSetupDialog.Ask(panel, Locale.TriggerSimpleWhen, when, v => when = v,
            v => v == SimpleTriggerWhen.Always ? Locale.TriggerSimpleWhenAlways : Locale.TriggerSimpleWhenAiming);
        SimpleSetupDialog.Ask(panel, Locale.TriggerSimpleFire, fire, v => fire = v,
            v => v == SimpleTriggerFire.Hold ? Locale.TriggerSimpleFireHold : Locale.TriggerSimpleFireTap);
        SimpleSetupDialog.Ask(panel, Locale.AimSimpleFeel, feel, v => feel = v, SimpleSetupDialog.FeelLabel);
        panel.Children.Add(SimpleSetupDialog.Text(Locale.TriggerSimpleKeysHint, 0.7));

        bool header = false;
        AToggle? master = config.ToggleState.AutoTrigger
            ? null
            : SimpleSetupDialog.Recommend(panel, ref header, Locale.TriggerSimpleRecMaster, Locale.TriggerSimpleRecMasterWhy);

        if (!SimpleSetupDialog.Show(Locale.TriggerSimpleTitle, panel, owner)) return null;
        if (master?.Checked == true) config.ToggleState.AutoTrigger = true;

        var trigger = TriggerSimpleSetup.Build(new ActionTrigger(), kind, when, fire, feel);
        trigger.Name = string.Format(Locale.AimSimpleProfileName, KindLabel(kind));
        return trigger;
    }
}
