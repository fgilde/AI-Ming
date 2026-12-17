namespace Loupedeck.PowerAimPlugin;

/// <summary>Shared by the button actions.</summary>
internal static class ActionParameters
{
    /// <summary>A button face: the item's title, its state below, the background says on / off / unknown.</summary>
    public static BitmapImage Face(PluginImageSize size, RemoteItem? item, Boolean connected, String state, Boolean lit)
    {
        using var bitmap = new BitmapBuilder(size);
        bitmap.Clear(!connected || item is null ? new BitmapColor(32, 32, 32) : lit ? new BitmapColor(16, 124, 16) : new BitmapColor(64, 64, 64));
        bitmap.DrawText((item?.Title ?? "?") + (state.Length > 0 ? "\n" + state : ""), connected ? BitmapColor.White : new BitmapColor(150, 150, 150));
        return bitmap.ToImage();
    }
}

/// <summary>A button per toggle, aim profile and trigger: press switches it, the face shows on or off.</summary>
public class ToggleCommand : PluginDynamicCommand
{
    private RemoteClient Client => ((PowerAimPlugin)this.Plugin).Client;

    protected override Boolean OnLoad()
    {
        var client = this.Client;
        client.CatalogChanged += this.Rebuild;
        client.ItemChanged += id => { if (id.Length == 0) this.ActionImageChanged(); else this.ActionImageChanged(id); };
        this.Rebuild();
        return true;
    }

    private void Rebuild()
    {
        this.RemoveAllParameters();
        foreach (var item in this.Client.Items.Where(i => i.Kind == "toggle").OrderBy(i => i.Group).ThenBy(i => i.Title))
            this.AddParameter(item.Id, item.Title, item.Group);
        this.ParametersChanged();
        this.ActionImageChanged();
    }

    protected override void RunCommand(String actionParameter) => this.Client.Toggle(actionParameter);

    protected override String GetCommandDisplayName(String actionParameter, PluginImageSize imageSize) =>
        this.Client.Find(actionParameter)?.Title ?? "";

    protected override BitmapImage GetCommandImage(String actionParameter, PluginImageSize imageSize)
    {
        var client = this.Client;
        var item = client.Find(actionParameter);
        Boolean on = item?.Value != 0;
        return ActionParameters.Face(imageSize, item, client.Connected, !client.Connected ? "–" : on ? "ON" : "OFF", on);
    }
}

/// <summary>A button per config: press loads it.</summary>
public class ConfigCommand : PluginDynamicCommand
{
    private RemoteClient Client => ((PowerAimPlugin)this.Plugin).Client;

    protected override Boolean OnLoad()
    {
        var client = this.Client;
        client.CatalogChanged += this.Rebuild;
        client.ItemChanged += id => { if (id.Length == 0) this.ActionImageChanged(); };
        this.Rebuild();
        return true;
    }

    private void Rebuild()
    {
        this.RemoveAllParameters();
        foreach (var item in this.Client.Items.Where(i => i.Kind == "command").OrderBy(i => i.Group).ThenBy(i => i.Title))
            this.AddParameter(item.Id, item.Title, item.Group);
        this.ParametersChanged();
        this.ActionImageChanged();
    }

    protected override void RunCommand(String actionParameter) => this.Client.RunCommand(actionParameter);

    protected override String GetCommandDisplayName(String actionParameter, PluginImageSize imageSize) =>
        this.Client.Find(actionParameter)?.Title ?? "";

    protected override BitmapImage GetCommandImage(String actionParameter, PluginImageSize imageSize)
    {
        var client = this.Client;
        var item = client.Find(actionParameter);
        return ActionParameters.Face(imageSize, item, client.Connected, item?.Group ?? "", false);
    }
}

/// <summary>A dial per slider: turning changes it by the slider's own step, the display shows the value.</summary>
public class SliderAdjustment : PluginDynamicAdjustment
{
    private RemoteClient Client => ((PowerAimPlugin)this.Plugin).Client;

    public SliderAdjustment() : base(false)
    {
    }

    protected override Boolean OnLoad()
    {
        var client = this.Client;
        client.CatalogChanged += this.Rebuild;
        client.ItemChanged += id => { if (id.Length == 0) this.AdjustmentValueChanged(); else this.AdjustmentValueChanged(id); };
        this.Rebuild();
        return true;
    }

    private void Rebuild()
    {
        this.RemoveAllParameters();
        foreach (var item in this.Client.Items.Where(i => i.Kind == "slider").OrderBy(i => i.Title))
            this.AddParameter(item.Id, item.Title, item.Group);
        this.ParametersChanged();
        this.AdjustmentValueChanged();
    }

    protected override void ApplyAdjustment(String actionParameter, Int32 diff) => this.Client.Adjust(actionParameter, diff);

    protected override String GetAdjustmentDisplayName(String actionParameter, PluginImageSize imageSize) =>
        this.Client.Find(actionParameter)?.Title ?? "";

    protected override String GetAdjustmentValue(String actionParameter) =>
        this.Client.Connected ? this.Client.Find(actionParameter)?.Text ?? "" : "–";
}
