namespace Loupedeck.PowerAimPlugin;

/// <summary>
///     Puts the app's toggles, sliders, aim profiles, triggers and configs on a Loupedeck. It only talks to
///     the app's remote control on this PC and sends no keystrokes.
/// </summary>
public class PowerAimPlugin : Plugin
{
    private const string CatalogSetting = "catalog";

    public override Boolean UsesApplicationApiOnly => true;
    public override Boolean HasNoApplication => true;

    internal RemoteClient Client { get; } = new();

    public override void Load()
    {
        // The items known from the last run, so assigned buttons keep their names while the app is off.
        if (this.TryGetPluginSetting(CatalogSetting, out var known) && !String.IsNullOrEmpty(known)) this.Client.Import(known);

        this.Client.CatalogChanged += () => this.SetPluginSetting(CatalogSetting, this.Client.Export(), false);
        this.Client.StatusChanged += (connected, text) =>
            this.OnPluginStatusChanged(connected ? Loupedeck.PluginStatus.Normal : Loupedeck.PluginStatus.Warning, text);
        this.Client.Start();
    }

    public override void Unload() => this.Client.Dispose();
}

/// <summary>The plugin belongs to no application window: its actions are always available.</summary>
public class PowerAimApplication : ClientApplication
{
    protected override String GetProcessName() => "";
}
