using System.ComponentModel;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Interop;
using Nextended.Core.Extensions;
using Nextended.Core.Helper;
using PowerAim.Config;
using PowerAim.Types;
using PowerAim.UI.UILibrary;

namespace PowerAim;

/// <summary>
///     Tray icon. With <c>ToggleState.CloseToTray</c> on, closing the window only hides it here (and switches
///     Global Active off); the icon's menu offers what the title bar does: Global Active, model, config,
///     movement method, gamepad send mode, and the real exit.
/// </summary>
public partial class MainWindow
{
    [DllImport("user32.dll")] private static extern bool SetForegroundWindow(IntPtr hWnd);

    private System.Windows.Forms.NotifyIcon? _tray;
    private ContextMenu? _trayMenu;
    private bool _exiting, _trayHintShown;

    private void InitTray()
    {
        _tray = new System.Windows.Forms.NotifyIcon
        {
            // The window title, not the product name: it is the name this run shows everywhere else.
            Text = Title,
            Icon = Environment.ProcessPath is { } exe ? System.Drawing.Icon.ExtractAssociatedIcon(exe) : null,
            Visible = true,
        };
        _tray.MouseClick += (_, e) =>
        {
            if (e.Button == System.Windows.Forms.MouseButtons.Left) ShowFromTray();
            else if (e.Button == System.Windows.Forms.MouseButtons.Right) OpenTrayMenu();
        };
    }

    /// <summary>Closes the app for real, whatever the close-to-tray setting says.</summary>
    internal void ExitApp()
    {
        _exiting = true;
        Close();
    }

    internal void ShowFromTray()
    {
        Show();
        if (WindowState == WindowState.Minimized) WindowState = WindowState.Normal;
        Activate();
    }

    private void Window_Closing(object sender, CancelEventArgs e)
    {
        if (_exiting || !AppConfig.Current.ToggleState.CloseToTray || _tray is null) return;
        e.Cancel = true;
        SetActive(false);
        AppConfig.Current.Save();
        // Not inside Closing itself: a window may not change its visibility while it is closing.
        Dispatcher.BeginInvoke(Hide);
        if (_trayHintShown) return;
        _trayHintShown = true;
        _tray.ShowBalloonTip(3000, Title, Locale.TrayStillRunning, System.Windows.Forms.ToolTipIcon.None);
    }

    private void OpenTrayMenu()
    {
        var config = AppConfig.Current;
        // Rebuilt on every open so it shows the current state. Normally the click itself has already closed an
        // open menu; if one is still up, this click only closes it.
        if (_trayMenu is { IsOpen: true } open)
        {
            open.IsOpen = false;
            return;
        }
        var menu = _trayMenu = new ContextMenu { Placement = PlacementMode.MousePoint };
        menu.Items.Add(Item(Locale.TrayOpen, ShowFromTray));
        menu.Items.Add(Item(Locale.GlobalActive, () => SetActive(!AppConfig.Current.ToggleState.GlobalActive), config.ToggleState.GlobalActive));
        menu.Items.Add(new Separator());
        menu.Items.Add(Choice(Locale.Models, ModelListBox.Items.Cast<object>().Select(m => m.ToString()!), m => m,
            config.LastLoadedModel, m => LoadModel(m)));
        menu.Items.Add(Choice(Locale.Configs, ConfigsListBox.Items.Cast<object>().Select(c => c.ToString()!), c => c,
            Path.GetFileName(config.Path ?? AppConfig.DefaultConfigPath), c => LoadConfig(Path.Combine(Path.GetDirectoryName(AppConfig.DefaultConfigPath)!, c))));
        menu.Items.Add(Choice(Locale.MouseMovementMethod, Enum.GetValues<MouseMovementMethod>(), MovementMethodPicker.ShortName,
            config.DropdownState.MouseMovementMethod, m => _ = PickMovementMethodAsync(m)));
        menu.Items.Add(Choice(Locale.GamepadSendCommandMode, Enum.GetValues<GamepadSendMode>(), m => m.ToDescriptionString(),
            config.DropdownState.GamepadSendMode, SetGamepadSendMode));
        menu.Items.Add(new Separator());
        menu.Items.Add(Item(Locale.TrayExit, ExitApp));
        menu.IsOpen = true;
        // Without a foreground window of ours the menu would stay open when the user clicks elsewhere.
        if (PresentationSource.FromVisual(menu) is HwndSource source) SetForegroundWindow(source.Handle);
    }

    // A state entry (isChecked given) is checkable, so screen readers announce on/off; the menu is rebuilt on
    // every open, so the tick always shows the real state.
    private static MenuItem Item(string header, Action onClick, bool? isChecked = null)
    {
        var item = new MenuItem { Header = header, IsCheckable = isChecked.HasValue, IsChecked = isChecked == true };
        item.Click += (_, _) => onClick();
        return item;
    }

    /// <summary>A submenu with one entry per value; the current one is ticked.</summary>
    private static MenuItem Choice<T>(string header, IEnumerable<T> values, Func<T, string> name, T? current, Action<T> pick)
    {
        var parent = new MenuItem { Header = header };
        foreach (var value in values)
            parent.Items.Add(Item(name(value), () => pick(value), EqualityComparer<T>.Default.Equals(value, current)));
        parent.IsEnabled = parent.Items.Count > 0;
        return parent;
    }
}
