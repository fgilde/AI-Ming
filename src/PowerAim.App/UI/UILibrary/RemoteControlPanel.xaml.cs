using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using PowerAim.Extensions;
using PowerAim.Remote;
using PowerAim.UI.Visuality;

namespace PowerAim.UI.UILibrary;

/// <summary>
///     The remote control page: switch the server on, see its state and token, install the device plugins,
///     choose what a device may control, try each item, and read the last requests.
/// </summary>
public partial class RemoteControlPanel : UserControl
{
    /// <summary>The Loupedeck plugin package shipped beside the app (built by tools/build.ps1).</summary>
    public static string PluginPackage => Path.Combine(AppContext.BaseDirectory, "integrations", "PowerAim.lplug4");

    private static readonly string PluginServiceFolder = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "Logi", "LogiPluginService");
    private static readonly string PluginsFolder = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Logi", "LogiPluginService", "Plugins");

    /// <summary>The Stream Deck plugin package shipped beside the app (built by tools/build.ps1).</summary>
    public static string StreamDeckPackage => Path.Combine(AppContext.BaseDirectory, "integrations", "PowerAim.streamDeckPlugin");

    private static readonly string StreamDeckFolder = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Elgato", "StreamDeck");

    private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(5) };

    private readonly ObservableCollection<Row> _rows = [];
    private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromMilliseconds(500) };

    private static RemoteSettings Settings => RemoteSettings.Current;
    private static RemoteServer Server => RemoteServer.Instance;

    public RemoteControlPanel()
    {
        InitializeComponent();
        if (DesignerProperties.GetIsInDesignMode(this)) return;

        PortBox.Text = Settings.Port.ToString();
        TokenBox.Text = Settings.Token;
        ItemsGrid.ItemsSource = _rows;

        // Values, state and log are only read while the page is on screen.
        _timer.Tick += (_, _) => Refresh();
        IsVisibleChanged += (_, _) =>
        {
            if (IsVisible) { ApplyTexts(); Refresh(); _timer.Start(); }
            else _timer.Stop();
        };
    }

    // On every visit, not once at creation: the page is created before the app knows its language,
    // and the language can change while the app runs.
    private void ApplyTexts()
    {
        ServerTitle.Text = Locale.RemoteControl;
        ServerIntro.Text = Locale.RemoteIntro;
        ServerPanel.Children.Clear();
        var enable = ServerPanel.AddToggle(Locale.RemoteEnable, t => t.WithInfo(Locale.RemoteEnableInfo));
        enable.Checked = Settings.Enabled;
        enable.Changed += (_, e) =>
        {
            Settings.Enabled = e.Value;
            Settings.Save();
            Server.Apply();
            Refresh();
        };
        PortLabel.Text = Locale.RemotePort;
        PortApply.Content = Locale.RemoteApply;
        TokenLabel.Text = Locale.RemoteToken;
        TokenCopy.Content = Locale.RemoteCopy;
        TokenNew.Content = Locale.RemoteNewToken;
        TokenInfo.Text = Locale.RemoteTokenInfo;

        PluginIntro.Text = Locale.RemotePluginIntro;
        PluginInstall.Content = Locale.RemotePluginInstall;
        StreamDeckIntro.Text = Locale.RemoteStreamDeckIntro;
        StreamDeckInstall.Content = Locale.RemoteStreamDeckInstall;

        ItemsTitle.Text = Locale.RemoteItemsTitle;
        ItemsIntro.Text = Locale.RemoteItemsIntro;
        string[] headers = [Locale.RemoteColAllowed, Locale.RemoteColGroup, Locale.RemoteColName, Locale.RemoteColValue, "Id", ""];
        for (int i = 0; i < headers.Length; i++) ItemsGrid.Columns[i].Header = headers[i];
        LogTitle.Text = Locale.RemoteLogTitle;
    }

    private void Refresh()
    {
        StatusText.Text = Server.Running ? string.Format(Locale.RemoteStatusRunning, Server.BaseUrl, Server.Clients)
            : Server.Error is { } error ? string.Format(Locale.RemoteStatusError, Settings.Port, error)
            : Locale.RemoteStatusOff;

        PluginStatus.Text = !Directory.Exists(PluginServiceFolder) ? Locale.RemotePluginNoService
            : Directory.Exists(Path.Combine(PluginsFolder, "PowerAim")) || File.Exists(Path.Combine(PluginsFolder, "PowerAimPlugin.link"))
                ? Locale.RemotePluginInstalled
                : Locale.RemotePluginNotInstalled;

        StreamDeckStatus.Text = !Directory.Exists(StreamDeckFolder) ? Locale.RemoteStreamDeckNoApp
            : Directory.Exists(Path.Combine(StreamDeckFolder, "Plugins", "com.gilde.poweraim.sdPlugin")) ? Locale.RemotePluginInstalled
            : Locale.RemotePluginNotInstalled;

        var items = RemoteCatalog.Items();
        bool same = items.Count == _rows.Count;
        for (int i = 0; same && i < items.Count; i++) same = _rows[i].Id == items[i].Id && _rows[i].Title == items[i].Title;
        if (!same)
        {
            _rows.Clear();
            foreach (var item in items) _rows.Add(new Row(item));
        }
        for (int i = 0; i < items.Count; i++) _rows[i].Text = items[i].Text(items[i].Get());

        var log = Server.Log;
        LogText.Text = log.Length == 0
            ? Locale.RemoteLogEmpty
            : string.Join("\n", log.Reverse().Take(15).Select(l => $"{l.Time:HH:mm:ss}  {l.Status}  {l.Request}"));
    }

    private void PortApply_Click(object sender, RoutedEventArgs e)
    {
        if (!int.TryParse(PortBox.Text, out int port) || port is < 1024 or > 65535)
        {
            new NoticeBar(Locale.RemotePortInvalid, 4000).Show();
            PortBox.Text = Settings.Port.ToString();
            return;
        }
        Settings.Port = port;
        Settings.Save();
        Server.Apply();
        Refresh();
    }

    private void TokenCopy_Click(object sender, RoutedEventArgs e) => Copy(Settings.Token);

    private void TokenNew_Click(object sender, RoutedEventArgs e)
    {
        Settings.Token = RemoteSettings.NewToken();
        Settings.Save();
        TokenBox.Text = Settings.Token;
    }

    private void PluginInstall_Click(object sender, RoutedEventArgs e) => Install(PluginPackage);

    private void StreamDeckInstall_Click(object sender, RoutedEventArgs e) => Install(StreamDeckPackage);

    private static void Install(string package)
    {
        if (!File.Exists(package))
        {
            new NoticeBar(string.Format(Locale.RemotePluginFileMissing, package), 6000).Show();
            return;
        }
        // The device's software owns this file type: opening the package installs the plugin.
        try { Process.Start(new ProcessStartInfo(package) { UseShellExecute = true }); }
        catch (Exception ex) when (ex is Win32Exception or InvalidOperationException)
        {
            new NoticeBar(string.Format(Locale.ErrorFormat, ex.Message), 6000).Show();
        }
    }

    // Goes through the server like a device would, so a working test means the whole way works.
    private async void Test_Click(object sender, RoutedEventArgs e)
    {
        if ((sender as FrameworkElement)?.Tag is not Row row) return;
        if (!Server.Running)
        {
            new NoticeBar(Locale.RemoteTestOff, 4000).Show();
            return;
        }
        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Post, row.Address);
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", Settings.Token);
            using var response = await Http.SendAsync(request);
            new NoticeBar(string.Format(Locale.RemoteTestResult, (int)response.StatusCode), 2500).Show();
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException)
        {
            new NoticeBar(string.Format(Locale.ErrorFormat, ex.Message), 5000).Show();
        }
        Refresh();
    }

    private void CopyAddress_Click(object sender, RoutedEventArgs e)
    {
        if ((sender as FrameworkElement)?.Tag is Row row) Copy("POST " + row.Address);
    }

    private static void Copy(string text)
    {
        try
        {
            Clipboard.SetText(text);
            new NoticeBar(Locale.RemoteCopied, 2000).Show();
        }
        catch (System.Runtime.InteropServices.COMException)
        {
            // Another program holds the clipboard right now.
        }
    }

    /// <summary>One line of the items table.</summary>
    public sealed class Row(RemoteItem item) : INotifyPropertyChanged
    {
        public event PropertyChangedEventHandler? PropertyChanged;

        public string Id { get; } = item.Id;
        public string Group { get; } = item.Group;
        public string Title { get; } = item.Title;
        public string TestLabel => Locale.RemoteTest;
        public string CopyLabel => Locale.RemoteCopyAddress;

        /// <summary>What a device sends to press this item once.</summary>
        public string Address { get; } = $"{Server.BaseUrl}/api/items/{Uri.EscapeDataString(item.Id)}/" + item.Kind switch
        {
            RemoteKind.Slider => "adjust?steps=1",
            RemoteKind.Command => "run",
            _ => "toggle",
        };

        public string Text
        {
            get;
            set
            {
                if (field == value) return;
                field = value;
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Text)));
            }
        } = "";

        public bool Allowed
        {
            get => !Settings.Blocked.Contains(Id);
            set
            {
                if (value ? Settings.Blocked.Remove(Id) : Settings.Blocked.Add(Id)) Settings.Save();
            }
        }
    }
}
