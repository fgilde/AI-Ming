using PowerAim.Core;
using PowerAim.Input;
using Microsoft.Xaml.Behaviors.Core;
using Nextended.Core;
using Nextended.Core.Extensions;
using Nextended.Core.Helper;
using Nextended.UI.Helper;
using PowerAim.Other;
using PowerAim.Class;
using PowerAim.Config;
using PowerAim.Extensions;
using PowerAim.Localization;
using PowerAim.Models;
using PowerAim.Types;
using PowerAim.UI.UILibrary;
using PowerAim.UI.Visuality;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Runtime.CompilerServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Forms;
using System.Windows.Input;
using Nextended.UI.Input;
using Nextended.UI.WPF.Extensions;
using Application = System.Windows.Application;
using Brushes = System.Windows.Media.Brushes;
using Button = System.Windows.Controls.Button;
using SaveFileDialog = Microsoft.Win32.SaveFileDialog;

namespace PowerAim;

public partial class MainWindow
{
    #region Main Variables

    public static MainWindow? Instance => Application.Current.Dispatcher.Invoke(() => Application.Current.MainWindow as MainWindow);


    private bool _uiCreated;
    private FileManager _fileManager;
    // AntiRecoilManager (UI-thread DispatcherTimer that called MouseManager.DoAntiRecoil)
    // has been removed — the legacy anti-recoil now lives in AntiRecoilAction so it
    // honours GlobalActive / the BETA toggle / pausing like every other action.


    private bool _currentlySwitching;
    private FrameworkElement? _currentScrollViewer;

    // Keyed by filename. Each entry carries the resolved GitHub source (fork or upstream)
    // so the download click can hit the right repo directly. See FileManager.RetrieveAndMergeFromRepos.
    private readonly Dictionary<string, GitHubFile> _availableModels = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, GitHubFile> _availableConfigs = new(StringComparer.OrdinalIgnoreCase);

    #endregion Main Variables

    #region Loading Window

    public AppConfig? Config { get; internal set; }

    public InputBindingManager? BindingManager { get; private set; }


    private readonly GlobalSearchController _search;

    public MainWindow()
    {
        InitializeComponent();

        // Show a progress dialog while a (slow, silent) TensorRT engine build runs.
        HookTensorRtBuildUi();

        _search = new GlobalSearchController(this, GlobalSearchButton, GlobalSearchPopup, GlobalSearchBox,
            GlobalSearchResults, GlobalSearchHint, () => CurrentMenu, (menu, animate) => NavigateTo(menu, animate));
        CommandBindings.Add(new System.Windows.Input.CommandBinding(OpenSearchCommand, (_, _) => _search.Open()));

        while (App.Logs.Any())
        {
            OutputTextBox.Text += Environment.NewLine+App.Logs.Pop()+Environment.NewLine;
        }

        OutputTextBox.Text += Environment.NewLine;
        var writer = new TextBoxStreamWriter(OutputTextBox);
        Console.SetOut(writer);
        
        // Same as original: ConfigLoaded rebuilds UI. LoadConfig sets _configLoadInProgress
        // so nested selection-changed loads cannot re-enter while CreateUI runs.
        AppConfig.ConfigLoaded += (s, e) => CreateUI();
        Console.WriteLine(Locale.InitUIMessage);
        Config = AppConfig.Load();

        DataContext = this;

        LoadLastModel();

        if (!string.IsNullOrEmpty(ApplicationConstants.ShowOnly))
        {
            Sidebar.Visibility = Visibility.Collapsed;
            _ = SwitchScrollPanels(FindName(ApplicationConstants.ShowOnly) as ScrollViewer);
            CurrentMenu = ApplicationConstants.ShowOnly;
        }

        //Console.WriteLine(JsonConvert.SerializeObject(Dictionary.toggleState));
        Console.WriteLine(Locale.UICompleteMessage);
        Console.WriteLine("Compiled with Cuda: " + ApplicationConstants.IsCudaBuild);

        // Floating config-label tab — a separate window that sits just above the title bar, so it
        // shows the config name OUTSIDE the shell without altering the main window's content.
        Loaded += (_, _) => ShowConfigLabelOverlay();
        LocationChanged += (_, _) => _configLabelOverlay?.Reposition();
        SizeChanged += (_, _) => _configLabelOverlay?.Reposition();
        StateChanged += (_, _) => _configLabelOverlay?.Reposition();
        Activated += (_, _) => _configLabelOverlay?.Reposition();
        IsVisibleChanged += (_, _) => _configLabelOverlay?.Reposition();
        InitTray();
        Closed += (_, _) => { _configLabelOverlay?.Close(); _configLabelOverlay = null; };
    }

    private global::PowerAim.UI.Visuality.ConfigLabelOverlay? _configLabelOverlay;

    private void ShowConfigLabelOverlay()
    {
        if (_configLabelOverlay != null) return;
        try
        {
            _configLabelOverlay = new global::PowerAim.UI.Visuality.ConfigLabelOverlay(this);
            _configLabelOverlay.Show();
            _configLabelOverlay.Reposition();
        }
        catch
        {
            // The tab is cosmetic — never let it break startup.
            _configLabelOverlay = null;
        }
    }

    private bool _uiRebuildInProgress;

    private void CreateUI()
    {
        if (_uiRebuildInProgress) return;
        _uiRebuildInProgress = true;
        try
        {
        string? menu = null;
        var isRecreating = IsInitialized && _uiCreated;
        if (isRecreating && CurrentMenu != nameof(AimMenu))
        {
            menu = CurrentMenu;
            _ = NavigateTo(nameof(AimMenu), false);
        }

        if (!isRecreating && !string.IsNullOrEmpty(AppConfig.Current?.Language))
        {
            Check.TryCatch<Exception>(() => CultureInfo.CurrentUICulture = new CultureInfo(AppConfig.Current.Language));
        }

        _uiCreated = false;
        Check.TryCatch<Exception>(GamepadManager.Init);

        PowerAim.UI.Theme.ThemeManager.Apply();

        _currentScrollViewer = FindName(nameof(AimMenu)) as FrameworkElement;
        if (_currentScrollViewer is null) throw new NullReferenceException("CurrentScrollViewer is null");

        _fileManager?.Dispose();
        _fileManager = new FileManager(ModelListBox, SelectedModelNotifier, ConfigsListBox, SelectedConfigNotifier);

        // Needed to import annotations into MakeSense
        if (!File.Exists(Path.Combine(ApplicationConstants.LabelsBasePath, "labels.txt"))) File.WriteAllText(Path.Combine(ApplicationConstants.LabelsBasePath, "labels.txt"), "Enemy");

        if (BindingManager is not null)
        {
            BindingManager.OnBindingPressed -= BindingOnKeyPressed;
            BindingManager.OnBindingReleased -= BindingOnKeyReleased;
            BindingManager.Dispose();
        }

        // Gamepad input comes through GamepadManager (it owns and swaps the readers), not a reader of the manager's own.
        BindingManager = new InputBindingManager(enableGamepad: false);
        BindingManager.AttachGamepadReader(new GamepadManagerReader());
        OnPropertyChanged(nameof(BindingManager));

        // Seed the default keybinds in one pass (was nine near-identical registration calls).
        // nameof(b.X) yields the same binding id ("X") the explicit calls used, so this is 1:1.
        var b = AppConfig.Current.BindingSettings;
        // NOTE: MagnifierKeybind is intentionally absent — the magnifier's start key is now the unified
        // per-tool keybind (USER_TOOL_<id>) registered by the Tools list row's AKeyChanger.
        (string Id, StoredInputBinding Bind)[] keybindDefaults =
        [
            (nameof(b.MagnifierZoomInKeybind),   b.MagnifierZoomInKeybind),
            (nameof(b.MagnifierZoomOutKeybind),  b.MagnifierZoomOutKeybind),
            (nameof(b.DynamicFOVKeybind),        b.DynamicFOVKeybind),
            (nameof(b.ModelSwitchKeybind),       b.ModelSwitchKeybind),
            (nameof(b.AntiRecoilKeybind),        b.AntiRecoilKeybind),
            (nameof(b.DisableAntiRecoilKeybind), b.DisableAntiRecoilKeybind),
            (nameof(b.Gun1Key),                  b.Gun1Key),
            (nameof(b.Gun2Key),                  b.Gun2Key),
        ];
        foreach (var (id, bind) in keybindDefaults)
            BindingManager.RegisterBinding(id, bind);

        LoadAimMenu();
        LoadTools();
        LoadSettingsMenu();
        LoadGamepadSettingsMenu();
        LoadAutoPlayMenu();
        LoadCreditsMenu();
        LoadStoreMenuAsync();
        LoadGlobalUI();

        BindingManager.OnBindingPressed += BindingOnKeyPressed;
        BindingManager.OnBindingReleased += BindingOnKeyReleased;

        ModelListBox.EnsureRenderedAndInitialized();
        ConfigsListBox.EnsureRenderedAndInitialized();
        Width += 1;
        Task.Delay(10).ContinueWith(task => Dispatcher.Invoke(() => Width -= 1));
        // ModelMenuTabControl.SelectedIndex = 0;
        _uiCreated = true;

        // Instrument every page with drag-reorder + hide-X chrome and apply persisted layout.
        // Deferred so XAML+CreateUI children have finished landing in the visual tree.
        Dispatcher.BeginInvoke(new Action(() =>
        {
            AttachLayoutManagers();
            BindHiddenBoxesPillForCurrentPage();
            // The active GPU is per-config (AISettings.InferenceGpuDeviceId). The picker popup reads
            // it live, but the title-bar pill label is only set on startup / manual change — refresh
            // it on every config load so it doesn't show the previous config's card.
            _gpuPicker?.RefreshLabel();
        }), System.Windows.Threading.DispatcherPriority.Loaded);

        if (isRecreating && menu is not null)
        {
            _ = NavigateTo(menu, false);
        }
        }
        finally { _uiRebuildInProgress = false; }
    }

    internal AIManager AIManager => AIManager.Instance;


    public bool IsModelLoaded => FileManager.AIManager?.IsModelLoaded ?? false;
    public bool IsNotModelLoaded => !IsModelLoaded;

    /// <summary>
    ///     Bottom status-strip text: the loaded model + its ACTIVE execution provider, or a
    ///     loading / failed / no-model state. Always reflects reality (the provider is the one ORT
    ///     actually negotiated, so a DirectML build shows "DirectML", a CPU fallback shows "Cpu"), so the
    ///     user can see at a glance what's really running.
    /// </summary>
    public string ModelStatusText
    {
        get
        {
            var model = Config?.LastLoadedModel;
            if (string.IsNullOrEmpty(model)) model = "—";
            if (FileManager.CurrentlyLoadingModel) return $"{model}  ·  …";
            var pl = FileManager.AIManager?.PredictionLogic;
            if (pl is { IsLoaded: true }) return $"{model}  ·  {pl.ExecutionProvider}";
            if (!string.IsNullOrEmpty(pl?.LoadError)) return $"{model}  ·  {Locale.ModelLoadFailed}";
            return $"{model}  ·  —";
        }
    }

    /// <summary>
    ///     True while a model load is in flight (and at startup before the first load attempt
    ///     resolves). Drives <see cref="PowerAim.UI.UILibrary.NoModelCard"/>'s loading spinner so the "no model"
    ///     message doesn't flash during the brief startup load. Set to false once a load resolves
    ///     (success or failure) or when there is nothing to load.
    /// </summary>
    public bool ModelLoadPending
    {
        get;
        private set
        {
            if (field != value)
            {
                field = value;
                OnPropertyChanged(nameof(ModelLoadPending));
            }
        }
    } = true;

    private void LoadGlobalUI()
    {
        TopCenterGrid.RemoveAll();
        TopCenterGrid.Add(new CaptureSourceSelect(), select =>
        {
            select.Selected += (sender, source) =>
            {
                LoadModel();
            };
        });
        TopCenterGrid.AddToggleWithKeyBind(Locale.GlobalActive, nameof(Locale.GlobalActive), BindingManager, toggle =>
        {
            toggle.WithInfo(Locale.GlobalActiveInfo);
            toggle.BindTo(() => AppConfig.Current.ToggleState.GlobalActive);
            toggle.Changed += (s, e) => SetActive(e.Value);
        }, border => border.Background = Brushes.Transparent, changer =>
        {
            changer.Margin = new Thickness(9, 0, 0, 0);
            changer.CanEditMinTime = true;
            // The Global Active hotkey must always work, even when the "keybinds only while Global
            // Active" gate is on — otherwise there'd be no way to switch it back on by hotkey.
            changer.IgnoreGlobalActiveGate = true;
        });
        TopCenterGrid.Children.Add(new PowerAim.UI.UILibrary.MovementMethodPicker(PickMovementMethodAsync));
        TopCenterGrid.Children.Add(BuildAutoPausedChip());
    }

    private EventHandler? _autoPauseChipHandler;

    /// <summary>Next to Global Active: says that auto-pause holds the loop while PowerAim (or another non-game) has focus.</summary>
    private Border BuildAutoPausedChip()
    {
        var amber = System.Windows.Media.Color.FromRgb(0xFF, 0xC8, 0x60);
        var text = new StackPanel { Orientation = System.Windows.Controls.Orientation.Horizontal };
        text.Children.Add(new TextBlock
        {
            Text = "", FontFamily = new System.Windows.Media.FontFamily("Segoe Fluent Icons,Segoe MDL2 Assets"), FontSize = 11,
            Foreground = new System.Windows.Media.SolidColorBrush(amber), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 6, 0)
        });
        text.Children.Add(new TextBlock
        {
            Text = Locale.AutoPausedHint, FontFamily = new System.Windows.Media.FontFamily("Segoe UI Variable Small"), FontSize = 11,
            Foreground = new System.Windows.Media.SolidColorBrush(amber), VerticalAlignment = VerticalAlignment.Center
        });
        var chip = new Border
        {
            Child = text,
            CornerRadius = new CornerRadius(8),
            Padding = new Thickness(8, 3, 9, 3),
            Margin = new Thickness(8, 0, 4, 0),
            VerticalAlignment = VerticalAlignment.Center,
            Background = new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromArgb(0x26, amber.R, amber.G, amber.B)),
            BorderBrush = new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromArgb(0x80, amber.R, amber.G, amber.B)),
            BorderThickness = new Thickness(1),
            ToolTip = Locale.AutoPausedTooltip,
            Visibility = AutoPauseManager.IsAutoPaused ? Visibility.Visible : Visibility.Collapsed,
        };
        if (_autoPauseChipHandler != null) AutoPauseManager.StateChanged -= _autoPauseChipHandler;
        _autoPauseChipHandler = (_, _) => Dispatcher.BeginInvoke(() =>
            chip.Visibility = AutoPauseManager.IsAutoPaused ? Visibility.Visible : Visibility.Collapsed);
        AutoPauseManager.StateChanged += _autoPauseChipHandler;
        return chip;
    }

    public void SetActive(bool active)
    {
        AppConfig.Current.ToggleState.GlobalActive = active;
        PowerAim.UI.Theme.ThemeManager.Apply();
    }

    public Visibility GetVisibilityFor(string feature)
    {
        return ApplicationConstants.DisabledFeatures.Contains(feature) ? Visibility.Collapsed : Visibility.Visible;
    }

    private async void LoadStoreMenuAsync()
    {
        await LoadStoreMenu();
    }

    private GpuPickerController? _gpuPicker;

    /// <summary>Suppresses the spurious onSelect a combo raises while populating (auto-selects its first
    /// item) so building the model-settings dropdowns can't trigger a model reload at startup.</summary>
    private bool _buildingModelDropdowns;


    #endregion Loading Window




    #region Fancy UI Calculations
    private double currentGradientAngle;



    #endregion Fancy UI Calculations


    internal override void OnPropertyChanged([CallerMemberName] string? propertyName = null)
    {
        if (propertyName == nameof(IsModelLoaded))
        {
            OnPropertyChanged(nameof(IsNotModelLoaded));
            OnPropertyChanged(nameof(ModelStatusText)); // refresh the status-strip model/provider text
            ModelLoadPending = false; // the load attempt resolved (loaded or failed)
        }
        base.OnPropertyChanged(propertyName);
    }

    public void CallPropertyChanged(string name)
    {
        OnPropertyChanged(name);
    }

    // --- TensorRT engine-build progress dialog ------------------------------------------------------
    private PowerAim.UI.Visuality.TensorRtBuildDialog? _trtDialog;
    private System.Windows.Threading.DispatcherTimer? _trtShowDelay;

    /// <summary>
    ///     Subscribe to the session factory's TensorRT build notifications so we can show a progress
    ///     dialog while the (slow, silent) engine build runs. The show is delayed ~1.5s so a fast/cached
    ///     build doesn't flash a dialog.
    /// </summary>
    private void HookTensorRtBuildUi()
    {
        PowerAim.AI.TensorRtBuildCoordinator.BuildStarted += OnTensorRtBuildStarted;
        PowerAim.AI.TensorRtBuildCoordinator.BuildFinished += OnTensorRtBuildFinished;
    }

    private void OnTensorRtBuildStarted(string modelName) => Dispatcher.BeginInvoke(new Action(() =>
    {
        if (_trtDialog != null) return; // one at a time
        _trtShowDelay?.Stop();
        _trtShowDelay = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromMilliseconds(1500) };
        _trtShowDelay.Tick += (_, _) =>
        {
            _trtShowDelay?.Stop();
            _trtShowDelay = null;
            if (_trtDialog != null) return;

            _trtDialog = new PowerAim.UI.Visuality.TensorRtBuildDialog(modelName) { Owner = this };
            PowerAim.UI.Visuality.TensorRtBuildDialog.BuildOutcome outcome;
            try { _trtDialog.ShowDialog(); outcome = _trtDialog.Outcome; }
            finally { _trtDialog = null; }

            if (outcome == PowerAim.UI.Visuality.TensorRtBuildDialog.BuildOutcome.SwitchToCuda)
            {
                // The native build can't be aborted — force a CONCURRENT CUDA load (no engine build). The
                // orphaned TensorRT load discards its result via FileManager's generation guard. Persisting
                // the pref means it won't try TensorRT again until the user re-selects it.
                AppConfig.Current.AISettings.PreferredExecutionProvider = PowerAim.Config.ExecutionProviderPreference.Cuda;
                var model = Config?.LastLoadedModel;
                if (!string.IsNullOrEmpty(model))
                    _ = _fileManager.LoadModel(model, System.IO.Path.Combine(ApplicationConstants.ModelsBasePath, model), force: true);
            }
        };
        _trtShowDelay.Start();
    }));

    private void OnTensorRtBuildFinished() => Dispatcher.BeginInvoke(new Action(() =>
    {
        _trtShowDelay?.Stop();
        _trtShowDelay = null;
        _trtDialog?.Close(); // closes if shown; Outcome stays None (the build finished on its own)
    }));

    private MagnifierDialog? _magnifier;

}