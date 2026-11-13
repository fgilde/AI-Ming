using System.Windows;
using System.Windows.Input;
using PowerAim.AI;
using PowerAim.Class.Native;
using PowerAim.Config;
using PowerAim.Extensions;
using Nextended.UI.WPF.Extensions;

namespace PowerAim.UI.Visuality;

/// <summary>Editor for the team colour filter in <see cref="AISettings"/> (mode, HSV range, sample strips).</summary>
public partial class TeamColorDialog
{
    public TeamColorDialog()
    {
        InitializeComponent();
        DataContext = this;

        var ai = AppConfig.Current.AISettings;
        SettingsPanel.AddDropdown(Locale.TeamColorMode, ai.TeamColorMode, v => ai.TeamColorMode = v).WithInfo(Locale.TeamColorModeInfo);
        SettingsPanel.AddSlider(Locale.TeamHueMin, "°", 1, 5, 0, 360, false, 0, false).WithInfo(Locale.TeamHueTooltip).BindTo(() => ai.TeamHueMin);
        SettingsPanel.AddSlider(Locale.TeamHueMax, "°", 1, 5, 0, 360, false, 0, false)
            .InitWith(s => s.WithInfo(Locale.TeamHueTooltip)).BindTo(() => ai.TeamHueMax);
        SettingsPanel.AddSlider(Locale.TeamSatMin, "%", 1, 5, 0, 100, false, 0, false).WithInfo(Locale.TeamSatInfo).BindTo(() => ai.TeamSatMin);
        SettingsPanel.AddSlider(Locale.TeamSatMax, "%", 1, 5, 0, 100, false, 0, false).WithInfo(Locale.TeamSatInfo).BindTo(() => ai.TeamSatMax);
        SettingsPanel.AddSlider(Locale.TeamValMin, "%", 1, 5, 0, 100, false, 0, false).WithInfo(Locale.TeamValInfo).BindTo(() => ai.TeamValMin);
        SettingsPanel.AddSlider(Locale.TeamValMax, "%", 1, 5, 0, 100, false, 0, false).WithInfo(Locale.TeamValInfo).BindTo(() => ai.TeamValMax);
        SettingsPanel.AddToggle(Locale.TeamSampleAbove).WithInfo(Locale.TeamSampleSideInfo).BindTo(() => ai.TeamSampleAbove);
        SettingsPanel.AddToggle(Locale.TeamSampleBelow).WithInfo(Locale.TeamSampleSideInfo).BindTo(() => ai.TeamSampleBelow);
        SettingsPanel.AddToggle(Locale.TeamSampleLeft).WithInfo(Locale.TeamSampleSideInfo).BindTo(() => ai.TeamSampleLeft);
        SettingsPanel.AddToggle(Locale.TeamSampleRight).WithInfo(Locale.TeamSampleSideInfo).BindTo(() => ai.TeamSampleRight);
        SettingsPanel.AddSlider(Locale.TeamSampleExtent, "%", 1, 5, 1, 200, false, 0, false)
            .InitWith(s => s.WithInfo(Locale.TeamSampleExtentTooltip)).BindTo(() => ai.TeamSampleExtentPct);
        SettingsPanel.AddSlider(Locale.TeamMatch, "%", 1, 5, 1, 100, false, 0, false)
            .InitWith(s => s.WithInfo(Locale.TeamMatchTooltip)).BindTo(() => ai.TeamMatchPct);
    }

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        this.HideForCaptureIfEnabled();
    }

    private void Close_Click(object sender, RoutedEventArgs e) => Close();

    private void Titlebar_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ChangedButton == MouseButton.Left) DragMove();
    }
}
