using PowerAim.Core;
using PowerAim.MouseMovement.ddxoftSupport;
using PowerAim.MouseMovement.RazerSupport;
using Nextended.Core.Extensions;
using Nextended.Core.Helper;
using PowerAim.Other;
using PowerAim.Config;
using PowerAim.Extensions;
using PowerAim.Input;
using PowerAim.Input.HidHide;
using PowerAim.Localization;
using PowerAim.Models;
using PowerAim.MouseMovement.GHubSupport;
using PowerAim.Types;
using PowerAim.UI.UILibrary;
using PowerAim.UI.Visuality;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using Nextended.UI.Native;
using Nextended.UI.WPF.Extensions;
using Application = System.Windows.Application;
using Brushes = System.Windows.Media.Brushes;
using Button = System.Windows.Controls.Button;

namespace PowerAim;

public partial class MainWindow
{
    #region Menu Loading

    private void LoadAimMenu()
    {
        ConfigSettings.RemoveAll();
        ModelSettings.RemoveAll();
        AimAssist.RemoveAll();
        PredictionConfig.RemoveAll();
        TriggerBot.RemoveAll();
        RapidFire.RemoveAll();
        AntiRecoil.RemoveAll();
        FOVConfig.RemoveAll();
        ESPConfig.RemoveAll();

        #region Aim Assist

        var keybind = AppConfig.Current.BindingSettings;
        AimAssist.AddTitle(Locale.AimAssist, true);
        AimAssist.AddToggleWithKeyBind(Locale.AimAssist, nameof(Locale.AimAssist), BindingManager).WithInfo(Locale.AimAssistInfo).BindTo(() => AppConfig.Current.ToggleState.AimAssist).BindActiveStateColor(AimAssist);

        // The aim KEY, EMA smoothing and prediction settings used to live here as globals. They are now
        // PER-PROFILE (each profile carries its own aim key + feel) and edited in the profile page, so
        // the global controls are gone — only the master AimAssist toggle and the profile list remain.

        // Aim profiles — formerly the separate "Aim Config" card, now merged into this one card
        // (the configs are a list, so a dedicated card no longer earns its place). All per-profile
        // tuning (sensitivity, region, smart-tracking, smoothing, …) lives in the profile edit page;
        // the active profile feeds the live pipeline. Added directly with NO nested ATitle — a
        // nested title would halt this section's collapse animation (ATitle.ApplyState stops at the
        // next ATitle), leaving the list stuck visible.
        var aimProfileList = new global::PowerAim.UI.UILibrary.AimProfileList { Margin = new Thickness(4) };
        aimProfileList.BindTo(() => AppConfig.Current.AimSettings.Profiles);
        AimAssist.Children.Add(aimProfileList);
        AimAssist.AddButton(Locale.LiveTuning, b => b.WithInfo(Locale.LiveTuningInfo)).Reader.Click += (_, _) =>
            PowerAim.UI.Visuality.LiveTuningWindow.Open(this);

        AimAssist.AddSeparator();
        AimAssist.Visibility = GetVisibilityFor(nameof(AimAssist));

        #endregion Aim Assist

        #region Model Settings

        ModelSettings.AddTitle(Locale.ModelSettings);
        ModelSettings.AddKeyChanger(nameof(AppConfig.Current.BindingSettings.ModelSwitchKeybind), () => keybind.ModelSwitchKeybind, BindingManager).WithInfo(Locale.ModelSwitchKeybindInfo);
        ModelSettings.AddCredit("", Locale.ModelKeyBindHelp);

        // Image-size override (only used for dynamic-shape models)
        ModelSettings.AddSlider(Locale.ImageSizeOverride, Locale.Pixels, 32, 32, 192, 1280)
            .InitWith(s => s.WithInfo(Locale.ImageSizeOverrideHelp))
            .BindTo(() => AppConfig.Current.SliderSettings.ImageSize);

        // Execution provider + precision. Changing either reloads the model so it takes effect. Auto
        // picks the best available for THIS build/machine (TensorRT → CUDA → DirectML → CPU); the
        // actually-active provider is appended to the model menu title. FP16 ≈ halves GPU cost
        // (TensorRT does it natively; CUDA/DirectML need an <model>.fp16.onnx sibling). The build guard
        // stops the combo's populate-time auto-select from reloading the model at startup.
        _buildingModelDropdowns = true;

        // Offer ONLY the providers this binary can actually run — probe the native for CUDA/DirectML and
        // check the TensorRT plugin. A DirectML build shows [Auto, DirectML, CPU]; a CUDA build shows
        // [Auto, CUDA, TensorRT, CPU]. (Before, all four showed everywhere and picking an absent one just
        // silently fell back — misleading.) Auto always fits since it self-selects.
        // Gate by BUILD first (deterministic), then by whether the provider can actually run on this
        // machine. The CUDA build ships CUDA+TensorRT (never DirectML); the DirectML build ships only
        // DirectML — so we never offer a provider the binary can't load. CanWork then hides e.g. CUDA on
        // a CUDA build running without an NVIDIA GPU. Auto always fits (it self-selects + falls back).
        var eps = new List<ExecutionProviderPreference> { ExecutionProviderPreference.Auto };
        if (ApplicationConstants.IsCudaBuild)
        {
            if (PowerAim.AI.Contracts.OnnxHelper.CanWork(PowerAim.AI.Contracts.OnnxExecutionProvider.Cuda))
                eps.Add(ExecutionProviderPreference.Cuda);
            if (PowerAim.AI.TensorRtRuntime.SupportedInThisBuild())
                eps.Add(ExecutionProviderPreference.Tensorrt);
        }
        else
        {
            // DirectML build: always offer DirectML — it IS the runtime shipped in this binary. Don't hide
            // it behind a CanWork probe (which can reject it for subtle option/registration reasons even
            // when it works at session time); if DML genuinely can't init, the load falls back to CPU and
            // the diagnostic explains why — better than silently omitting the only GPU option.
            eps.Add(ExecutionProviderPreference.DirectML);
        }
        eps.Add(ExecutionProviderPreference.Cpu);
        // If a saved preference isn't available in this build (e.g. CUDA pref carried onto a DirectML
        // build), show Auto rather than a blank selection — the chain falls back to the same place anyway.
        var epShown = eps.Contains(AppConfig.Current.AISettings.PreferredExecutionProvider)
            ? AppConfig.Current.AISettings.PreferredExecutionProvider
            : ExecutionProviderPreference.Auto;
        ModelSettings.AddDropdown(Locale.ExecutionProvider, epShown, eps,
            v =>
            {
                if (_buildingModelDropdowns || AppConfig.Current.AISettings.PreferredExecutionProvider == v) return;
                AppConfig.Current.AISettings.PreferredExecutionProvider = v;
                LoadModel();
            },
            d => d.WithInfo(Locale.ExecutionProviderHelp));
        ModelSettings.AddDropdown(Locale.ModelPrecisionLabel, AppConfig.Current.AISettings.Precision,
            v =>
            {
                if (_buildingModelDropdowns || AppConfig.Current.AISettings.Precision == v) return;
                AppConfig.Current.AISettings.Precision = v;
                LoadModel();
            },
            d => d.WithInfo(Locale.ModelPrecisionHelp));
        _buildingModelDropdowns = false;

        // CUDA / TensorRT setup assistant — CUDA build only (the DirectML build can't target TensorRT).
        // The dialog shows what's active / present / missing and helps enable TensorRT (from a local zip,
        // download, or NVIDIA's page). LoadModel is passed so it can reload after setup / a provider swap.
        if (PowerAim.AI.TensorRtRuntime.SupportedInThisBuild())
        {
            ModelSettings.AddButton(Locale.CudaSetupOpen).WithInfo(Locale.CudaSetupOpenInfo).Reader.Click += (_, _) =>
                new PowerAim.UI.Visuality.CudaSetupDialog(() => LoadModel()) { Owner = this }.ShowDialog();
        }

        // Run Performance Benchmark — while it runs (can take a while: it samples several image sizes),
        // turn the button itself into the progress indicator: disable it + swap its caption to "running",
        // then restore. (RunBenchmarkClick has no per-step progress to show a determinate bar.)
        var benchBtn = ModelSettings.AddButton(Locale.RunBenchmark).WithInfo(Locale.RunBenchmarkInfo);
        benchBtn.Reader.Click += async (_, _) =>
        {
            var original = benchBtn.Text;
            benchBtn.Text = Locale.BenchmarkRunning;
            benchBtn.IsEnabled = false;
            try { await RunBenchmarkClick(); }
            finally { benchBtn.Text = original; benchBtn.IsEnabled = true; }
        };

        ModelSettings.AddSeparator();

        #endregion

        #region Config Settings

        ConfigSettings.AddTitle(Locale.ConfigSettings);
        ConfigSettings.AddButton(Locale.SaveConfig).WithInfo(Locale.SaveConfigInfo).Reader.Click += (s, e) => new ConfigSaver { Owner = this }.ShowDialog();
        ConfigSettings.AddSeparator();

        #endregion

        #region Config


        PredictionConfig.AddTitle(Locale.PredictionConfig, true);
        // PredictionMethod is now per-profile (legacy-path feel) — edited in the aim profile page.
        PredictionConfig.AddDropdown(Locale.DetectionAreaType, AppConfig.Current.DropdownState.DetectionAreaType, v => AppConfig.Current.DropdownState.DetectionAreaType = v).WithInfo(Locale.DetectionAreaTypeInfo);
        PredictionConfig.AddSlider(Locale.MaxInferenceFPS, Locale.FPS, 1, 5, 0, 240)
            .InitWith(s => s.WithInfo(Locale.MaxInferenceFPSHelp))
            .BindTo(() => AppConfig.Current.SliderSettings.MaxInferenceFPS);
        PredictionConfig.AddButton(Locale.TargetClassesButton).WithInfo(Locale.TargetClassesInfo).Reader.Click += (_, _) =>
        {
            var classes = FileManager.AIManager?.PredictionLogic?.ModelClasses
                          ?? new Dictionary<int, string>();
            new TargetClassDialog(classes) { Owner = this }.ShowDialog();
        };
        PredictionConfig.AddButton(Locale.DetectionMasksMenuItem).WithInfo(Locale.DetectionMasksInfo).Reader.Click += (_, _) =>
        {
            new DetectionMasksDialog { Owner = this }.ShowDialog();
        };
        PredictionConfig.AddButton(Locale.TeamColorFilter, b => b.WithInfo(Locale.TeamColorFilterInfo)).Reader.Click += (_, _) =>
            new TeamColorDialog { Owner = this }.ShowDialog();
        PredictionConfig.AddSlider(Locale.IgnoreMinOverlap, "%", 1, 5, 0, 100, false, 0, false)
            .InitWith(s => s.WithInfo(Locale.IgnoreMinOverlapTooltip))
            .BindTo(() => AppConfig.Current.AISettings.IgnoreMinOverlapPct);
        PredictionConfig.AddToggle(Locale.CircularFov, t => t.WithInfo(Locale.CircularFovTooltip))
            .BindTo(() => AppConfig.Current.AISettings.CircularFov);
        PredictionConfig.AddToggle(Locale.ThirdPerson, t => t.WithInfo(Locale.ThirdPersonTooltip))
            .BindTo(() => AppConfig.Current.AISettings.ThirdPerson);
        PredictionConfig.AddSeparator();
        PredictionConfig.Visibility = GetVisibilityFor(nameof(PredictionConfig));

        // Spin up the aim profile manager (keybind activation + OCR auto-switch). Idempotent.
        PowerAim.AI.AimProfileManager.EnsureInitialized();

        #endregion Config


        #region Trigger Bot

        TriggerBot.AddTitle(Locale.AutoTrigger, true);
        TriggerBot.AddToggleWithKeyBind(Locale.AutoTrigger, nameof(Locale.AutoTrigger), BindingManager).WithInfo(Locale.AutoTriggerInfo).BindTo(() => AppConfig.Current.ToggleState.AutoTrigger).BindActiveStateColor(TriggerBot);
        TriggerBot.Add<TriggerList>().BindTo(() => AppConfig.Current.Triggers);

        TriggerBot.AddSeparator();
        TriggerBot.Visibility = GetVisibilityFor(nameof(TriggerBot));

        RapidFire.AddTitle(Locale.RapidFire, true);
        RapidFire.AddToggleWithKeyBind(Locale.RapidFire, nameof(Locale.RapidFire), BindingManager).WithInfo(Locale.RapidFireInfo)
            .BindTo(() => AppConfig.Current.ToggleState.RapidFire).BindActiveStateColor(RapidFire);
        RapidFire.AddMultiKeyChanger(Locale.RapidFireKeys, Locale.RapidFireKeysInfo).BindTo(() => AppConfig.Current.RapidFireSettings.Keys);
        RapidFire.AddSlider(Locale.RapidFireRate, Locale.RapidFireRateUnit, 1, 1, 1, 25).WithInfo(Locale.RapidFireRateInfo)
            .BindTo(() => AppConfig.Current.RapidFireSettings.ShotsPerSecond);
        RapidFire.AddDropdown(Locale.RapidFireMode, AppConfig.Current.RapidFireSettings.Mode, Enum.GetValues<RapidFireMode>(),
            v => AppConfig.Current.RapidFireSettings.Mode = v,
            toStringFn: m => m == RapidFireMode.Hold ? Locale.RapidFireModeHold : Locale.RapidFireModeToggle).WithInfo(Locale.RapidFireModeInfo);
        RapidFire.AddSeparator();
        RapidFire.Visibility = GetVisibilityFor(nameof(RapidFire));

        #endregion Trigger Bot

        #region Anti Recoil

        AntiRecoil.AddTitle(Locale.AntiRecoil, true);
        AntiRecoil.AddToggleWithKeyBind(Locale.AntiRecoil, nameof(Locale.AntiRecoil), BindingManager).WithInfo(Locale.AntiRecoilInfo)
            .BindTo(() => AppConfig.Current.ToggleState.AntiRecoil)
            .BindActiveStateColor(AntiRecoil);
        AntiRecoil.AddKeyChanger(nameof(AppConfig.Current.BindingSettings.AntiRecoilKeybind), () => keybind.AntiRecoilKeybind, BindingManager).WithInfo(Locale.AntiRecoilKeybindInfo);
        AntiRecoil.AddKeyChanger(nameof(AppConfig.Current.BindingSettings.DisableAntiRecoilKeybind), () => keybind.DisableAntiRecoilKeybind, BindingManager).WithInfo(Locale.DisableAntiRecoilKeybindInfo);

        // Profile list — replaces the old monolithic Legacy/BETA/Pattern UI. Each profile bundles
        // an engine variant + parameters + optional activation conditions (hotkey, OCR weapon
        // match). The AntiRecoilProfileManager handles radio activation + notifications.
        var profilesHelpLabel = new System.Windows.Controls.Label
        {
            Foreground = (System.Windows.Media.Brush)FindResource("FluentTextSecondary"),
            FontFamily = new System.Windows.Media.FontFamily("Segoe UI Variable Text"),
            FontSize = 11,
            Padding = new Thickness(0),
            Margin = new Thickness(8, 4, 8, 4),
            Content = Locale.AntiRecoilProfilesHelp,
        };
        AntiRecoil.Children.Add(profilesHelpLabel);

        var profileList = new global::PowerAim.UI.UILibrary.AntiRecoilProfileList { Margin = new Thickness(4) };
        profileList.BindTo(() => AppConfig.Current.AntiRecoilSettings.Profiles);
        AntiRecoil.Children.Add(profileList);

        // Pattern library is reachable from here too — the per-profile editor's pattern picker
        // reads from this library.
        AntiRecoil.AddButton(Locale.RecoilPatternsMenuItem).WithInfo(Locale.RecoilPatternsInfo).Reader.Click += (_, _) =>
        {
            new RecoilPatternsDialog { Owner = this }.ShowDialog();
        };

        AntiRecoil.AddSeparator();
        AntiRecoil.Visibility = GetVisibilityFor(nameof(AntiRecoil));

        // Spin up the profile manager (keybind subscriptions + OCR poll). Idempotent.
        PowerAim.AI.AntiRecoilProfileManager.EnsureInitialized();

        #endregion Anti Recoil

        #region FOV Config

        FOVConfig.AddTitle(Locale.FOVConfig, true);
        FOVConfig.AddToggleWithKeyBind(Locale.FOV, nameof(Locale.FOV), BindingManager).WithInfo(Locale.FOVInfo).BindTo(() => AppConfig.Current.ToggleState.FOV).BindActiveStateColor(FOVConfig);
        FOVConfig.AddToggleWithKeyBind(Locale.DynamicFOV, nameof(Locale.DynamicFOV), BindingManager).WithInfo(Locale.DynamicFOVInfo).BindTo(() => AppConfig.Current.ToggleState.DynamicFOV);
        FOVConfig.AddKeyChanger(nameof(AppConfig.Current.BindingSettings.DynamicFOVKeybind), () => keybind.DynamicFOVKeybind, BindingManager).WithInfo(Locale.DynamicFOVKeybindInfo);
        FOVConfig.AddColorChanger(Locale.FOVColor).WithInfo(Locale.FOVColorInfo).BindTo(() => AppConfig.Current.ColorState.FOVColor);

        // FOV now sizes the captured screen region itself (PredictionLogic downscales it to the
        // model input before inference), so its ceiling is the screen, not the model resolution.
        // Cap at the primary screen's smaller dimension so the centered capture box always fits.
        var primaryBounds = System.Windows.Forms.Screen.PrimaryScreen?.Bounds
                            ?? new System.Drawing.Rectangle(0, 0, 1920, 1080);
        int fovMax = Math.Max(10, Math.Min(primaryBounds.Width, primaryBounds.Height));
        var fovSizeSlider = FOVConfig.AddSlider(Locale.FOVSize, Locale.Size, 1, 1, 10, fovMax).WithInfo(Locale.FOVSizeInfo);
        fovSizeSlider.BindTo(() => AppConfig.Current.SliderSettings.FOVSize);
        var dynFovSizeSlider = FOVConfig.AddSlider(Locale.DynamicFOVSize, Locale.Size, 1, 1, 10, fovMax).WithInfo(Locale.DynamicFOVSizeInfo);
        dynFovSizeSlider.BindTo(() => AppConfig.Current.SliderSettings.DynamicFOVSize);
        // FOV max is screen-based and constant now (FOV sizes the capture region, not an inner
        // crop of the model input), so it no longer needs to re-cap when ImageSize changes.

        FOVConfig.AddSeparator();
        FOVConfig.Visibility = GetVisibilityFor(nameof(FOVConfig));

        #endregion FOV Config

        #region ESP Config

        ESPConfig.AddTitle(Locale.ESPConfig, true);
        ESPConfig.AddToggleWithKeyBind(Locale.ShowDetectedPlayer, nameof(Locale.ShowDetectedPlayer), BindingManager).WithInfo(Locale.ShowDetectedPlayerInfo).BindTo(() => AppConfig.Current.ToggleState.ShowDetectedPlayer).BindActiveStateColor(ESPConfig);
        ESPConfig.AddToggleWithKeyBind(Locale.ShowTriggerHeadArea, nameof(Locale.ShowTriggerHeadArea), BindingManager).WithInfo(Locale.ShowTriggerHeadAreaInfo).BindTo(() => AppConfig.Current.ToggleState.ShowTriggerHeadArea);
        ESPConfig.AddToggleWithKeyBind(Locale.ShowAIConfidence, nameof(Locale.ShowAIConfidence), BindingManager).WithInfo(Locale.ShowAIConfidenceInfo).BindTo(() => AppConfig.Current.ToggleState.ShowAIConfidence);
        ESPConfig.AddToggleWithKeyBind(Locale.ShowTracers, nameof(Locale.ShowTracers), BindingManager).WithInfo(Locale.ShowTracersInfo).BindTo(() => AppConfig.Current.ToggleState.ShowTracers);
        ESPConfig.AddToggleWithKeyBind(Locale.ShowPredictedAim, nameof(Locale.ShowPredictedAim), BindingManager,
                t => t.WithInfo(Locale.ShowPredictedAimTooltip))
            .BindTo(() => AppConfig.Current.ToggleState.ShowPredictedAim);
        var sizeToggle = ESPConfig.AddToggleWithKeyBind(Locale.ShowSizes, nameof(Locale.ShowSizes), BindingManager).WithInfo(Locale.ShowSizesInfo).BindTo(() => AppConfig.Current.ToggleState.ShowSizes);
        sizeToggle.SetEnabled(AppConfig.Current.DropdownState.OverlayDrawingMethod != OverlayDrawingMethod.WpfWindowCanvas);

        NoticeBar w1 = null;
        NoticeBar w2 = null;
        ESPConfig.AddDropdown(Locale.DrawingMethod, AppConfig.Current.DropdownState.OverlayDrawingMethod, v =>
        {
            AppConfig.Current.DropdownState.OverlayDrawingMethod = v;
            sizeToggle.SetEnabled(v != OverlayDrawingMethod.WpfWindowCanvas);
            if (v == OverlayDrawingMethod.DesktopDC)
            {
                w1 = new NoticeBar(Locale.DrawingMethodWarning, 8000);
                w1.Closed += (s, e) => w1 = null;
                w1.Show();
                if (AppConfig.Current.ToggleState.GlobalActive && AppConfig.Current.ToggleState.ShowDetectedPlayer)
                {
                    AppConfig.Current.ToggleState.GlobalActive = false;
                    w2 = new NoticeBar(Locale.DisabledActiveStateForSafety, 10000);
                    w2.Closed += (s, e) => w2 = null;
                    w2.Show();
                }
            }
            else
            {
                w1?.Close();
                w2?.Close();
            }
        }).WithInfo(Locale.DrawingMethodInfo);

        ESPConfig.AddColorChanger(Locale.DetectedPlayerColor).WithInfo(Locale.DetectedPlayerColorInfo).BindTo(() => AppConfig.Current.ColorState.DetectedPlayerColor);


        ESPConfig.AddSlider(Locale.AIConfidenceFontSize, Locale.Size, 1, 1, 1, 30).WithInfo(Locale.AIConfidenceFontSizeInfo).BindTo(() => AppConfig.Current.SliderSettings.AIConfidenceFontSize);

        ESPConfig.AddSlider(Locale.CornerRadius, Locale.Radius, 1, 1, 0, 100).WithInfo(Locale.CornerRadiusInfo).BindTo(() => AppConfig.Current.SliderSettings.CornerRadius);

        ESPConfig.AddSlider(Locale.BorderThickness, Locale.Thickness, 0.1, 1, 0.1, 10).WithInfo(Locale.BorderThicknessInfo).BindTo(() => AppConfig.Current.SliderSettings.BorderThickness);

        ESPConfig.AddSeparator();
        ESPConfig.Visibility = GetVisibilityFor(nameof(ESPConfig));

        #endregion ESP Config
    }

    private void LoadGamepadSettingsMenu()
    {
        void Reload()
        {
            if (_uiCreated)
            {
                _uiCreated = false;
                LoadGamepadSettingsMenu();
                _uiCreated = true;
            }
        }

        string error = "";
        try
        {
            GamepadManager.Init();
        }
        catch (Exception e)
        {
            error = e.Message;
        }
        if (!string.IsNullOrWhiteSpace(error) || !GamepadManager.CanSend)
            ButtonGamepadSettings.Foreground = Brushes.Red;
        else
            ButtonGamepadSettings.ClearValue(ForegroundProperty);
        GamepadSettingsConfig.RemoveAll();
        GamepadSettingsConfig.AddTitle(Locale.GamepadSettings, false);

        // Status at a glance (same signal as the red menu-button coloring above): green check when the
        // active send mode can output, red cross when it can't. "None" = output intentionally off → neutral.
        {
            var mode = AppConfig.Current.DropdownState.GamepadSendMode;
            bool disabled = mode == GamepadSendMode.None;
            bool ok = !disabled && string.IsNullOrWhiteSpace(error) && GamepadManager.CanSend;
            string glyph = disabled ? "" : ok ? "" : ""; // warning / check / cross
            System.Windows.Media.Brush brush = disabled
                ? Brushes.Gray
                : ok ? new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(0x3F, 0xB9, 0x50))
                     : new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(0xE5, 0x53, 0x4B));
            string text = disabled ? Locale.GamepadOutputDisabled : ok ? Locale.GamepadReadyToSend : Locale.GamepadNotSending;

            var statusRow = GamepadSettingsConfig.Add<System.Windows.Controls.StackPanel>(p =>
            {
                p.Orientation = System.Windows.Controls.Orientation.Horizontal;
                p.Margin = new Thickness(2, 2, 0, 8);
            });
            statusRow.Add<System.Windows.Controls.TextBlock>(t =>
            {
                t.Text = glyph;
                t.FontFamily = new System.Windows.Media.FontFamily("Segoe Fluent Icons,Segoe MDL2 Assets");
                t.FontSize = 16;
                t.Foreground = brush;
                t.VerticalAlignment = VerticalAlignment.Center;
                t.Margin = new Thickness(0, 0, 8, 0);
            });
            statusRow.Add<System.Windows.Controls.TextBlock>(t =>
            {
                t.Text = text;
                t.Foreground = brush;
                t.FontSize = 13;
                t.FontWeight = FontWeights.SemiBold;
                t.VerticalAlignment = VerticalAlignment.Center;
            });
        }

        GamepadSettingsConfig.AddDropdown(Locale.GamepadSendCommandMode, AppConfig.Current.DropdownState.GamepadSendMode, v =>
        {
            AppConfig.Current.DropdownState.GamepadSendMode = v;
            Reload();
        }).WithInfo(Locale.GamepadSendCommandModeInfo);

        if (!string.IsNullOrEmpty(error))
        {
            GamepadSettingsConfig.AddCredit(Locale.Status,
                Locale.Error + ": " + error, credit => credit.Description.Foreground = Brushes.Red);
        }

        if (AppConfig.Current.DropdownState.GamepadSendMode == GamepadSendMode.None)
        {
            GamepadSettingsConfig.AddCredit(Locale.None, Locale.GamepadModeNoneInfo);
        }
        else if (AppConfig.Current.DropdownState.GamepadSendMode == GamepadSendMode.ViGEm)
        {
            GamepadSettingsConfig.AddCredit("", Locale.ViGEmInfoText.FormatWith(Environment.NewLine));
            if (!GamepadManager.CanSend)
            {
                GamepadSettingsConfig.AddButton(Locale.GotoVigembusdriver, b =>
                {
                    b.Reader.Click += (s, e) =>
                    {
                        Process.Start(new ProcessStartInfo
                        {
                            FileName = "https://vigembusdriver.com",
                            UseShellExecute = true
                        });
                    };
                });
            }
            else
            {
                GamepadSettingsConfig.AddCredit(Locale.Status, $"{Locale.Great.ToUpper()}, {Locale.GamepadDriverSuccessMessage}");
            }
        }
        else if (AppConfig.Current.DropdownState.GamepadSendMode == GamepadSendMode.VJoy)
        {
            GamepadSettingsConfig.AddCredit("", Locale.vJoyInfoInfoText.FormatWith(Environment.NewLine));
            if (!GamepadManager.CanSend)
            {
                GamepadSettingsConfig.AddButton(Locale.InstallVJoy, b =>
                {
                    b.Reader.Click += (s, e) => WindowsHelper.RunResourceTool("vJoySetup.exe", null, _ => Reload());
                });
            }
            else
            {
                GamepadSettingsConfig.AddCredit(Locale.Status, $"{Locale.Great.ToUpper()}, {Locale.GamepadDriverSuccessMessage}");
            }
        }
        else if (AppConfig.Current.DropdownState.GamepadSendMode == GamepadSendMode.XInputHook)
        {
            GamepadSettingsConfig.AddCredit(Locale.Notice, Locale.XInputEmulationInfo);
            GamepadSettingsConfig.Add<AProcessPicker>(picker =>
            {
                picker.SelectedProcessModel = new ProcessModel { Title = AppConfig.Current.DropdownState.GamepadProcess };
                picker.PropertyChanged += (sender, e) =>
                {
                    if (e.PropertyName == nameof(picker.SelectedProcessModel))
                    {
                        AppConfig.Current.DropdownState.GamepadProcess = picker.SelectedProcessModel.Title;
                        Reload();
                    }
                };
            });
        }
        else if (AppConfig.Current.DropdownState.GamepadSendMode == GamepadSendMode.Internal)
        {
            GamepadSettingsConfig.AddCredit(Locale.InternalModeTitle, Locale.InternalModeInfo);
            if (GamepadManager.CanSend)
            {
                GamepadSettingsConfig.AddCredit(Locale.Status, $"{Locale.Great.ToUpper()}, {Locale.GamepadDriverSuccessMessage}");
            }
            else
            {
                GamepadSettingsConfig.AddCredit(Locale.Status, Locale.InternalModeInitialized, credit => credit.Description.Foreground = Brushes.Orange);
            }
        }
        else if (AppConfig.Current.DropdownState.GamepadSendMode == GamepadSendMode.DualShock4)
        {
            // DualShock4 rides the same ViGEmBus driver as ViGEm mode, so the diagnostics mirror it.
            GamepadSettingsConfig.AddCredit("", Locale.DualShock4InfoText);
            if (!GamepadManager.CanSend)
            {
                GamepadSettingsConfig.AddButton(Locale.GotoVigembusdriver, b =>
                {
                    b.Reader.Click += (s, e) => Process.Start(new ProcessStartInfo
                    {
                        FileName = "https://vigembusdriver.com",
                        UseShellExecute = true
                    });
                });
            }
            else
            {
                GamepadSettingsConfig.AddCredit(Locale.Status, $"{Locale.Great.ToUpper()}, {Locale.GamepadDriverSuccessMessage}");
            }
        }
        else if (AppConfig.Current.DropdownState.GamepadSendMode == GamepadSendMode.TitanTwo)
        {
            GamepadSettingsConfig.AddCredit("", Locale.TitanTwoInfoText);
            if (GamepadManager.CanSend)
            {
                GamepadSettingsConfig.AddCredit(Locale.Status, $"{Locale.Great.ToUpper()}, {Locale.GamepadDriverSuccessMessage}");
            }
            else
            {
                // Surface the sender's own diagnostic (DLL missing / wrong bitness) from the unwrapped
                // concrete sender; fall back to the generic info if it hasn't set one.
                var detail = GamepadManager.RawSender?.LastError;
                GamepadSettingsConfig.AddCredit(Locale.Status,
                    string.IsNullOrWhiteSpace(detail) ? Locale.TitanTwoInfoText : detail,
                    credit => credit.Description.Foreground = Brushes.Orange);
            }
        }

        // ── Aim output on the right stick ─────────────────────────────────────────────────────
        // Only used when the movement method is "Gamepad": how the aim's correction becomes stick deflection.
        {
            var cs = AppConfig.Current.ControllerSettings;
            GamepadSettingsConfig.AddTitle(Locale.StickOutputTitle, false);
            GamepadSettingsConfig.AddSlider(Locale.StickGameDeadzone, "%", 1, 1, 0, 50, false, 0, false)
                .InitWith(s => s.WithInfo(Locale.StickGameDeadzoneTooltip))
                .BindTo(() => cs.GameDeadzonePct);
            GamepadSettingsConfig.AddSlider(Locale.StickTurnSpeed, "px/s", 50, 100, 100, 20000, false, 0, false)
                .InitWith(s => s.WithInfo(Locale.StickTurnSpeedTooltip))
                .BindTo(() => cs.StickTurnSpeedPxPerSec);
            GamepadSettingsConfig.AddSlider(Locale.StickMaxOutput, "%", 1, 1, 5, 100, false, 0, false)
                .InitWith(s => s.WithInfo(Locale.StickMaxOutputTooltip))
                .BindTo(() => cs.MaxOutputPct);
            GamepadSettingsConfig.AddDropdown(Locale.StickResponseCurve, cs.ResponseCurve, v => cs.ResponseCurve = v,
                d => d.WithInfo(Locale.StickResponseCurveTooltip));
            GamepadSettingsConfig.AddSlider(Locale.StickManualOverride, "%", 1, 1, 0, 100, false, 0, false)
                .InitWith(s => s.WithInfo(Locale.StickManualOverrideTooltip))
                .BindTo(() => cs.ManualOverridePct);
            GamepadSettingsConfig.AddSlider(Locale.StickAntiStrafe, Locale.Amount, 1, 1, 0, 50, false, 0, false)
                .InitWith(s => s.WithInfo(Locale.StickAntiStrafeTooltip))
                .BindTo(() => cs.AntiStrafePct);
            GamepadSettingsConfig.AddToggle(Locale.StickInvertAiY, t => t.WithInfo(Locale.StickInvertAiYTooltip))
                .BindTo(() => cs.InvertAiY);
            GamepadSettingsConfig.AddToggle(Locale.StickAimLeft, t => t.WithInfo(Locale.StickAimLeftTooltip))
                .BindTo(() => cs.AimStickLeft);

            // Calibration tools: drive the virtual pad directly for a few seconds.
            void AddPatternButton(string title, string tooltip, string running, double seconds,
                Func<double, (double X, double Y, bool Bumper)> pattern)
            {
                var button = GamepadSettingsConfig.AddButton(title, b => b.WithInfo(tooltip));
                button.Reader.Click += async (_, _) =>
                {
                    if (!button.IsEnabled) return;
                    button.IsEnabled = false;
                    button.Text = running;
                    try
                    {
                        if (!await InputSender.PlayStickPatternAsync(pattern, seconds))
                            new NoticeBar(Locale.GamepadNotSending, 4000).Show();
                    }
                    finally
                    {
                        button.Text = title;
                        button.IsEnabled = true;
                    }
                };
            }
            AddPatternButton(Locale.StickDeadzoneCheck, Locale.StickDeadzoneCheckTooltip, Locale.StickToolRunning, 15,
                t => PowerAim.Input.Gamepad.StickTestPatterns.DeadzoneCheck(t, cs.GameDeadzonePct));
            AddPatternButton(Locale.StickOutputTest, Locale.StickOutputTestTooltip, Locale.StickToolRunning, 10,
                PowerAim.Input.Gamepad.StickTestPatterns.OutputTest);
        }

        // ── Controllers (primary) ─────────────────────────────────────────────────────────────
        // All detected pads + the virtual one in one tidy list, the current sync source tagged, with
        // per-row actions (use for sync / hide).
        GamepadSettingsConfig.AddTitle(Locale.ControllerManagerTitle, false);
        GamepadSettingsConfig.AddCredit("", Locale.ControllerManagerSubHeader);
        GamepadSettingsConfig.Children.Add(new PowerAim.UI.UILibrary.ControllerManageControl
        {
            Mode = PowerAim.UI.UILibrary.ControllerListMode.Manage,
            Margin = new Thickness(0, 4, 0, 8),
        });

        // One-click "make games read the virtual pad": games read the lowest XInput slot and an app
        // can't reassign slots, so this removes the physical from XInput (HidHide cloak / admin disable)
        // and reconnects the virtual to claim that slot. Undo restores the physical.
        if (AppConfig.Current.DropdownState.GamepadSendMode is GamepadSendMode.ViGEm
            or GamepadSendMode.VJoy or GamepadSendMode.Internal or GamepadSendMode.DualShock4)
        {
            GamepadSettingsConfig.AddButton(Locale.ControllerMakeVirtualPrimary, b =>
                b.Reader.Click += (s, e) => { PowerAim.Input.Gamepad.ControllerCatalog.MakeVirtualPrimary(); Reload(); }).WithInfo(Locale.ControllerMakeVirtualPrimaryInfo);
            GamepadSettingsConfig.AddButton(Locale.ControllerRestorePhysical, b =>
                b.Reader.Click += (s, e) => { PowerAim.Input.Gamepad.ControllerCatalog.RestorePhysical(); Reload(); }).WithInfo(Locale.ControllerRestorePhysicalInfo);
            GamepadSettingsConfig.AddCredit("", Locale.ControllerMakeVirtualHelp);
        }

        GamepadSettingsConfig.AddSeparator();

        // ── Details / diagnostics (collapsible) ───────────────────────────────────────────────
        // The slot map, sender internals, test pulses and the per-device hide config live here — handy
        // for troubleshooting but out of the way for everyday use.
        GamepadSettingsConfig.AddTitle(Locale.GamepadDetailsTitle, true);
        GamepadSettingsConfig.Children.Add(new PowerAim.UI.UILibrary.GamepadDiagnosticsPanel
        {
            Margin = new Thickness(0, 8, 0, 8),
        });

        if (AppConfig.Current.DropdownState.GamepadSendMode == GamepadSendMode.VJoy ||
            AppConfig.Current.DropdownState.GamepadSendMode == GamepadSendMode.ViGEm ||
            AppConfig.Current.DropdownState.GamepadSendMode == GamepadSendMode.Internal ||
            AppConfig.Current.DropdownState.GamepadSendMode == GamepadSendMode.DualShock4)
        {
            GamepadSettingsConfig.AddCredit(Locale.HIDHideHeader, Locale.HIDHideSubHeader);

            GamepadSettingsConfig.AddToggle(Locale.AutoHideControllerText, toggle =>
            {
                toggle.IsEnabled = File.Exists(HidHideHelper.GetHidHidePath());
                toggle.Changed += (s, e) => Reload();
            }).WithInfo(Locale.AutoHideControllerInfo).BindTo(() => AppConfig.Current.ToggleState.AutoHideController);

            GamepadSettingsConfig.AddFileLocator(Locale.HIDHidePath, "HidHideCLI.exe (HidHideCLI.exe)|HidHideCLI.exe", HidHideHelper.GetHidHidePath(), cfg:
                locator =>
                {
                    locator.FileSelected += (sender, args) => Reload();
                }).WithInfo(Locale.HIDHidePathInfo);

            if (!File.Exists(HidHideHelper.GetHidHidePath()))
            {
                GamepadSettingsConfig.AddButton(Locale.InstallHidHide, b =>
                {
                    b.Reader.Click += (s, e) => WindowsHelper.RunResourceTool("HidHide_1.5.230_x64.exe", null, _ => Reload());
                });
            }
        }
    }

    /// <summary>Helper used by <see cref="GamepadDiagnosticsPanel"/> to jump to the gamepad tester page.</summary>
    public void OpenGamepadTester() => _ = NavigateTo(nameof(GamepadTestPage));

    /// <summary>Helper used by <see cref="GamepadDiagnosticsPanel"/> to jump to the hidden-controllers page.</summary>
    public void OpenHiddenControllersPage() => _ = NavigateTo(nameof(HiddenControllersPage));

    private void BackToGamepadSettings_Click(object sender, RoutedEventArgs e) => _ = NavigateTo(nameof(GamepadSettings));

    private void LoadTools()
    {
        ToolsConfig.RemoveAll();

        // One-time migration: move the legacy standalone Magnifier hotkey onto the unified per-tool
        // start keybind so existing users keep their key (the old MagnifierKeybind global registration
        // was dropped from CreateUI — the Tools list row drives the magnifier now). The zoom-in/out
        // keybinds stay registered and live inside the magnifier's expandable panel.
        // NOTE: the BindingSettings indexer returns null for a never-set key (and named getters can too),
        // so this must be null-safe — a direct .IsValid here was a hard startup NRE.
        var bs = AppConfig.Current.BindingSettings;
        var magKey = AKeyChanger.CodeFor(MagnifierTool.ToolId, "USER_TOOL");
        if (bs[magKey] is not { IsValid: true } && bs.MagnifierKeybind is { IsValid: true })
            bs[magKey] = bs.MagnifierKeybind;

        // Same for the crosshair: the old "Show Custom Crosshair" toggle hotkey (stored under
        // "ShowCustomCrosshair") moves onto the Crosshair tool's start keybind.
        var crosshairKey = AKeyChanger.CodeFor(CrosshairTool.ToolId, "USER_TOOL");
        if (bs[crosshairKey] is not { IsValid: true } && bs[nameof(Locale.ShowCustomCrosshair)] is { IsValid: true })
            bs[crosshairKey] = bs[nameof(Locale.ShowCustomCrosshair)];

        // The unified Tools list: built-ins (Magnifier, Crosshair, HWID spoofer) + the user's custom tools.
        ToolsConfig.Add(new ToolsList { UserTools = AppConfig.Current.UserTools });

        ToolsConfig.AddSeparator();
        BuildSettingsExtras();
    }

    // Tracked across rebuilds: CreateUI() re-runs on every config load / language change, so we
    // tear down the previous stats timer + event subscriptions instead of stacking duplicates.
    private System.Windows.Threading.DispatcherTimer? _statsTimer;
    private System.ComponentModel.PropertyChangedEventHandler? _replayStatusHandler;
    private System.ComponentModel.PropertyChangedEventHandler? _learnStatusHandler;

    /// <summary>
    ///     Builds the new Settings-page cards added by the feature batch:
    ///     <list type="bullet">
    ///       <item>Active Processes — Auto-Pause + per-game profile switching</item>
    ///       <item>Overlays — Debug + Crosshair overlay toggles &amp; crosshair config</item>
    ///       <item>Stats — live session metrics + reset</item>
    ///     </list>
    /// </summary>
    private void BuildSettingsExtras()
    {
        // CreateUI() re-runs on every config load / language change. Clear these cards first so we
        // rebuild instead of appending duplicates, and tear down the previous stats timer + event
        // subscriptions (otherwise each language switch stacks another timer / handler on orphaned
        // controls).
        ActiveProcessesSettings.RemoveAll();
        OverlaySettings.RemoveAll();
        StatsCard.RemoveAll();
        HudOcrCard.RemoveAll();
        ReplayCard.RemoveAll();
        LearningCard.RemoveAll();

        _statsTimer?.Stop();
        if (_replayStatusHandler != null)
            PowerAim.AI.ReplayBuffer.Instance.PropertyChanged -= _replayStatusHandler;
        if (_learnStatusHandler != null)
            PowerAim.AI.AutoPlayLearningModel.Instance.PropertyChanged -= _learnStatusHandler;

        // ===== Active Processes (Auto-Pause + per-game profile switch) =====
        ActiveProcessesSettings.AddTitle(Locale.ActiveProcesses, true);
        ActiveProcessesSettings.AddToggle(Locale.AutoPauseOnFocusLoss)
            .InitWith(t => t.WithInfo(Locale.AutoPauseOnFocusLossTooltip))
            .BindTo(() => AppConfig.Current.ActiveProcessSettings.AutoPauseOnFocusLoss);
        ActiveProcessesSettings.AddToggle(Locale.AutoSwitchProfile)
            .InitWith(t => t.WithInfo(Locale.AutoSwitchProfileTooltip))
            .BindTo(() => AppConfig.Current.ActiveProcessSettings.AutoSwitchProfile);
        ActiveProcessesSettings.AddCredit("", Locale.MatchPatternHelp);

        // Inline editor for the optional "game whitelist". Comma-separated text-box is the
        // simplest path that round-trips cleanly through the ObservableCollection<string>.
        var whitelistInput = new System.Windows.Controls.TextBox
        {
            FontFamily = new System.Windows.Media.FontFamily("Segoe UI Variable Text"),
            FontSize = 13,
            MinHeight = 32,
            Margin = new Thickness(2, 4, 2, 4),
            TextWrapping = TextWrapping.Wrap,
            AcceptsReturn = false,
        };
        whitelistInput.WithInfo(Locale.GameProcessPatternsTooltip);
        whitelistInput.Text = string.Join(", ", AppConfig.Current.ActiveProcessSettings.GameProcessPatterns);
        whitelistInput.LostFocus += (_, _) =>
        {
            var list = AppConfig.Current.ActiveProcessSettings.GameProcessPatterns;
            list.Clear();
            foreach (var part in whitelistInput.Text.Split([',', '|'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
                list.Add(part);
        };
        ActiveProcessesSettings.Children.Add(whitelistInput);
        ActiveProcessesSettings.AddSeparator();


        // ===== Overlays (Debug + Crosshair) =====
        OverlaySettings.AddTitle(Locale.Overlays, true);
        OverlaySettings.AddToggleWithKeyBind(Locale.ShowDebugOverlay, nameof(Locale.ShowDebugOverlay), BindingManager)
            .InitWith(t => t.WithInfo(Locale.ShowDebugOverlayTooltip))
            .BindTo(() => AppConfig.Current.ToggleState.ShowDebugOverlay);
        OverlaySettings.AddToggleWithKeyBind(Locale.ShowInputVisualizer, nameof(Locale.ShowInputVisualizer), BindingManager) 
            .InitWith(t => t.WithInfo(Locale.ShowInputVisualizerTooltip))
            .BindTo(() => AppConfig.Current.ToggleState.ShowInputVisualizer);


        // The custom crosshair (toggle + shape/size/colours/detection-flash) now lives on the Tools
        // page as the built-in "Crosshair" tool — it's really a tool, not an overlay setting. See
        // ToolsList.BuildCrosshairPanel. Only the debug/input-visualizer overlays stay here.
        OverlaySettings.AddSeparator();

        // ===== Stats =====
        StatsCard.AddTitle(Locale.SessionStats, true);
        var fpsLabel       = new System.Windows.Controls.Label { Padding = new Thickness(0) };
        var msLabel        = new System.Windows.Controls.Label { Padding = new Thickness(0) };
        var detLabel       = new System.Windows.Controls.Label { Padding = new Thickness(0) };
        var shotsLabel     = new System.Windows.Controls.Label { Padding = new Thickness(0) };
        var framesLabel    = new System.Windows.Controls.Label { Padding = new Thickness(0) };
        var tacticalLabel  = new System.Windows.Controls.Label { Padding = new Thickness(0) };
        var durationLabel  = new System.Windows.Controls.Label { Padding = new Thickness(0) };

        foreach (var l in new[] { fpsLabel, msLabel, detLabel, shotsLabel, framesLabel, tacticalLabel, durationLabel })
        {
            l.Foreground = (System.Windows.Media.Brush)FindResource("FluentTextSecondary");
            l.FontFamily = new System.Windows.Media.FontFamily("Cascadia Mono,Consolas");
            l.FontSize = 12;
            l.Margin = new Thickness(2, 1, 2, 1);
            StatsCard.Children.Add(l);
        }

        _statsTimer = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromMilliseconds(250) };
        _statsTimer.Tick += (_, _) =>
        {
            var s = PowerAim.Class.SessionStats.Instance;
            fpsLabel.Content      = $"{Locale.StatFpsLabel,-19} {s.InstantFps:0.0}";
            msLabel.Content       = $"{Locale.StatInferenceTime,-19} {s.LastInferenceMs:0.0} ms";
            detLabel.Content      = $"{Locale.StatDetectionsLast,-19} {s.LastDetectionCount}";
            shotsLabel.Content    = $"{Locale.StatShotsFired,-19} {s.ShotsFired}";
            framesLabel.Content   = $"{Locale.StatFramesProcessed,-19} {s.FramesProcessed}";
            tacticalLabel.Content = $"{Locale.StatTacticalActions,-19} {s.TacticalActionsUsed}";
            durationLabel.Content = $"{Locale.StatSession,-19} {s.Duration:hh\\:mm\\:ss}";
        };
        _statsTimer.Start();

        StatsCard.AddButton(Locale.ResetStats).Reader.Click += (_, _) => PowerAim.Class.SessionStats.Instance.Reset();
        StatsCard.AddSeparator();

        // ===== HUD OCR =====
        HudOcrCard.AddTitle(Locale.HudOcr, true);
        HudOcrCard.AddToggleWithKeyBind(Locale.EnableHudOcr, nameof(Locale.EnableHudOcr), BindingManager)
            .InitWith(t => t.WithInfo(Locale.EnableHudOcrTooltip))
            .BindTo(() => AppConfig.Current.OcrSettings.Enabled);
        HudOcrCard.AddSlider(Locale.OcrInterval, Locale.MillisecondsShort, 50, 50, 100, 5000, true).WithInfo(Locale.OcrIntervalInfo)
            .BindTo(() => AppConfig.Current.OcrSettings.IntervalMs);
        HudOcrCard.AddToggleWithKeyBind(Locale.ShowOcrRegions, nameof(Locale.ShowOcrRegions), BindingManager)
            .InitWith(t => t.WithInfo(Locale.ShowOcrRegionsTooltip))
            .BindTo(() => AppConfig.Current.ToggleState.ShowOcrRegionsOverlay);
        HudOcrCard.AddButton(Locale.ConfigureOcrRegions).WithInfo(Locale.ConfigureOcrRegionsInfo).Reader.Click += (_, _) =>
        {
            new OcrRegionsDialog { Owner = this }.ShowDialog();
        };
        // Aim-disengage editing lived here historically (it edits OCR-driven rules); it now lives
        // in the per-profile aim edit page — semantically an aim-side feature, OCR is just the input.
        HudOcrCard.AddSeparator();

        // ===== Replay Buffer =====
        ReplayCard.AddTitle(Locale.ReplayBuffer, true);
        ReplayCard.AddToggle(Locale.RecordRollingBuffer)
            .InitWith(t => t.WithInfo(Locale.RecordRollingBufferTooltip))
            .BindTo(() => AppConfig.Current.ReplaySettings.Enabled);
        ReplayCard.AddSlider(Locale.BufferLength, Locale.SecondsShort, 1, 1, 1, 30, true).WithInfo(Locale.BufferLengthInfo)
            .BindTo(() => AppConfig.Current.ReplaySettings.BufferSeconds);
        ReplayCard.AddSlider(Locale.JpegQuality, "", 1, 5, 10, 100, true).WithInfo(Locale.JpegQualityInfo)
            .BindTo(() => AppConfig.Current.ReplaySettings.JpegQuality);

        var replayStatus = new System.Windows.Controls.Label
        {
            Foreground = (System.Windows.Media.Brush)FindResource("FluentTextSecondary"),
            FontFamily = new System.Windows.Media.FontFamily("Cascadia Mono,Consolas"),
            FontSize = 12,
            Padding = new Thickness(0),
            Margin = new Thickness(2, 4, 2, 4),
            Content = Locale.FramesBufferedZero
        };
        ReplayCard.Children.Add(replayStatus);
        _replayStatusHandler = (_, _) =>
            Dispatcher.BeginInvoke(new Action(() =>
                replayStatus.Content = Locale.FramesBufferedFormat.FormatWith(PowerAim.AI.ReplayBuffer.Instance.FrameCount)));
        PowerAim.AI.ReplayBuffer.Instance.PropertyChanged += _replayStatusHandler;

        ReplayCard.AddButton(Locale.SaveReplayBuffer).WithInfo(Locale.SaveReplayBufferInfo).Reader.Click += async (_, _) =>
        {
            replayStatus.Content = Locale.Exporting;
            var folder = await PowerAim.AI.ReplayBuffer.Instance.ExportAsync();
            replayStatus.Content = folder is null
                ? Locale.NothingToExportEmpty
                : Locale.SavedToFormat.FormatWith(folder);
        };
        ReplayCard.AddButton(Locale.ClearBuffer).Reader.Click += (_, _) =>
            PowerAim.AI.ReplayBuffer.Instance.Clear();
        ReplayCard.AddSeparator();

        // ===== AutoPlay learning =====
        LearningCard.AddTitle(Locale.AutoPlayLearning, true);
        LearningCard.AddToggle(Locale.RecordPlaystyle)
            .InitWith(t => t.WithInfo(Locale.RecordPlaystyleTooltip))
            .BindTo(() => AppConfig.Current.AutoPlayLearningSettings.Recording);
        LearningCard.AddSlider(Locale.SampleInterval, Locale.MillisecondsShort, 50, 50, 50, 1000, true).WithInfo(Locale.SampleIntervalInfo)
            .BindTo(() => AppConfig.Current.AutoPlayLearningSettings.SampleIntervalMs);

        var learnStatus = new System.Windows.Controls.Label
        {
            Foreground = (System.Windows.Media.Brush)FindResource("FluentTextSecondary"),
            FontFamily = new System.Windows.Media.FontFamily("Cascadia Mono,Consolas"),
            FontSize = 12,
            Padding = new Thickness(0),
            Margin = new Thickness(2, 4, 2, 4)
        };
        UpdateLearnStatus(learnStatus);
        LearningCard.Children.Add(learnStatus);
        _learnStatusHandler = (_, _) =>
            Dispatcher.BeginInvoke(new Action(() => UpdateLearnStatus(learnStatus)));
        PowerAim.AI.AutoPlayLearningModel.Instance.PropertyChanged += _learnStatusHandler;
        PowerAim.AI.AutoPlay.DemonstrationStore.Instance.Changed += (_, _) =>
            Dispatcher.BeginInvoke(new Action(() => UpdateLearnStatus(learnStatus)));

        LearningCard.AddButton(Locale.SaveModel).WithInfo(Locale.LearningSaveModelInfo).Reader.Click += (_, _) =>
        {
            try
            {
                PowerAim.AI.AutoPlayLearningModel.Instance.Save(AppConfig.Current?.AutoPlayLearningSettings?.ModelPath);
                PowerAim.AI.AutoPlay.DemonstrationStore.Instance.Save(PowerAim.AI.AutoPlay.DemonstrationStore.DefaultPath);
                learnStatus.Content = Locale.SavedSamplesFormat.FormatWith(PowerAim.AI.AutoPlayLearningModel.Instance.TotalSamples);
            }
            catch (Exception ex) { learnStatus.Content = Locale.SaveFailedFormat.FormatWith(ex.Message); }
        };
        LearningCard.AddButton(Locale.LoadModel).WithInfo(Locale.LearningLoadModelInfo).Reader.Click += (_, _) =>
        {
            bool ok = PowerAim.AI.AutoPlayLearningModel.Instance.Load(AppConfig.Current?.AutoPlayLearningSettings?.ModelPath);
            ok |= PowerAim.AI.AutoPlay.DemonstrationStore.Instance.Load(PowerAim.AI.AutoPlay.DemonstrationStore.DefaultPath);
            learnStatus.Content = ok ? Locale.ModelLoaded : Locale.NoModelFileAtPath;
            UpdateLearnStatus(learnStatus);
        };
        LearningCard.AddButton(Locale.ClearModel).WithInfo(Locale.LearningClearModelInfo).Reader.Click += (_, _) =>
        {
            PowerAim.AI.AutoPlayLearningModel.Instance.Clear();
            PowerAim.AI.AutoPlay.DemonstrationStore.Instance.Clear();
            UpdateLearnStatus(learnStatus);
        };
        LearningCard.AddSeparator();

        // Apply current state of overlays in case the config was loaded with them already enabled.
        if (AppConfig.Current.ToggleState.ShowDebugOverlay)
            DebugOverlay.ShowOrHide(true);
        if (AppConfig.Current.ToggleState.ShowCrosshairOverlay)
            CrosshairOverlay.ShowOrHide(true);
        if (AppConfig.Current.ToggleState.ShowOcrRegionsOverlay)
            OcrRegionsOverlay.ShowOrHide(true);
    }

    private static void UpdateLearnStatus(System.Windows.Controls.Label label)
    {
        var model = PowerAim.AI.AutoPlayLearningModel.Instance;
        label.Content = string.Format(Locale.LearningStatusFormat, model.TotalSamples, model.StateCount) + Environment.NewLine +
                        string.Format(Locale.LearnedSamplesFormat, PowerAim.AI.AutoPlay.DemonstrationStore.Instance.Count);
    }


    internal void OpenSpoofer()
    {
        WindowsHelper.RunResourceToolAsAdmin("SecHex-GUI.exe", DefenderExclusionType.Folder, () => Topmost = false, _ => Topmost = AppConfig.Current.ToggleState.UITopMost);
    }


    private void ValidateMagnificationFactor()
    {
        AppConfig.Current.SliderSettings.MagnificationFactor =
            AppConfig.Current.SliderSettings.MagnificationFactor switch
            {
                < ApplicationConstants.MinMagnificationFactor => ApplicationConstants.MinMagnificationFactor,
                > ApplicationConstants.MaxMagnificationFactor => ApplicationConstants.MaxMagnificationFactor,
                _ => AppConfig.Current.SliderSettings.MagnificationFactor
            };
    }


    private void LoadAutoPlayMenu()
    {
        AutoPlayConfig.RemoveAll();
        AutoPlayProfiles.RemoveAll();

        // Status + live decision transparency: who is steering the bot right now (heuristic / Ollama / Jev),
        // what it chose and how sure it was — so a silent fallback is visible instead of just "feeling off".
        AutoPlayConfig.AddTitle(Locale.AutoPlayMenuTitle, true);
        AutoPlayConfig.Add<AutoPlayDecisionPanel>();
        AutoPlayConfig.Add<OllamaStatusIndicator>();
        AutoPlayConfig.Add<JevStatusIndicator>();

        // AutoPlay Toggle
        AutoPlayConfig.AddToggleWithKeyBind(Locale.AutoPlay, nameof(Locale.AutoPlay), BindingManager, toggle =>
        {
            toggle.WithInfo(Locale.AutoPlayToggleTooltip);
        }).BindTo(() => AppConfig.Current.ToggleState.AutoPlay);

        // Ollama Settings
        AutoPlayConfig.AddTitle(Locale.OllamaSettings);
        AutoPlayConfig.AddSlider(Locale.RequestTimeout, Locale.Seconds, 1, 5, 5, 120).WithInfo(Locale.OllamaTimeoutInfo).BindTo(() => AppConfig.Current.OllamaSettings.TimeoutSeconds);
        AutoPlayConfig.AddSlider(Locale.Temperature, "", 0.1, 0.1, 0.0, 1.0).WithInfo(Locale.OllamaTemperatureInfo).BindTo(() => AppConfig.Current.OllamaSettings.Temperature);
        AutoPlayConfig.AddSlider(Locale.ImageMaxSize, Locale.Pixels, 64, 128, 256, 1024).WithInfo(Locale.OllamaImageMaxSizeInfo).BindTo(() => AppConfig.Current.OllamaSettings.ImageMaxSize);
        AutoPlayConfig.AddSlider(Locale.ImageQuality, Locale.PercentSign, 5, 10, 30, 100).WithInfo(Locale.OllamaImageQualityInfo).BindTo(() => AppConfig.Current.OllamaSettings.ImageQuality);

        // Jev decision-model settings. URL / model / API key live in the config file (JevSettings) — the
        // defaults point at a local simple-jev server on :8000, no key needed.
        AutoPlayConfig.AddTitle(Locale.JevSettings);
        AutoPlayConfig.AddCredit("", Locale.JevSettingsHelp);
        AutoPlayConfig.AddSlider(Locale.RequestTimeout, Locale.Seconds, 1, 1, 1, 30).WithInfo(Locale.JevTimeoutInfo).BindTo(() => AppConfig.Current.JevSettings.TimeoutSeconds);
        AutoPlayConfig.AddSlider(Locale.JevMinConfidence, "", 0.05, 0.05, 0.0, 1.0).WithInfo(Locale.JevMinConfidenceInfo).BindTo(() => AppConfig.Current.JevSettings.MinConfidence);

        AutoPlayConfig.AddSeparator();

        // Decision models: the shared list profiles pick from (Jev, Ollama text/vision, learned, …).
        AutoPlayConfig.AddTitle(Locale.DecisionModels);
        AutoPlayConfig.AddCredit("", Locale.DecisionModelsHelp);
        AutoPlayConfig.Add<DecisionModelList>();
        AutoPlayConfig.AddSeparator();

        // Profiles Section
        AutoPlayProfiles.AddTitle(Locale.AutoPlayProfiles, true);
        AutoPlayProfiles.Add<AutoPlayProfileList>().BindTo(() => AppConfig.Current.AutoPlayProfiles);

        AutoPlayProfiles.AddSeparator();

        // Help Section
        AutoPlayProfiles.AddTitle(Locale.QuickStart);
        AutoPlayProfiles.AddCredit(Locale.QuickStartStep1Title, Locale.QuickStartStep1Body);
        AutoPlayProfiles.AddCredit(Locale.QuickStartStep2Title, Locale.QuickStartStep2Body);
        AutoPlayProfiles.AddCredit(Locale.QuickStartStep3Title, Locale.QuickStartStep3Body);
        AutoPlayProfiles.AddCredit(Locale.QuickStartStep4Title, Locale.QuickStartStep4Body);
        AutoPlayProfiles.AddCredit(Locale.QuickStartStep5Title, Locale.QuickStartStep5Body);

        AutoPlayProfiles.AddSeparator();
    }

    private void LoadSettingsMenu()
    {

        UISettings.RemoveAll();
        CaptureSettings.RemoveAll();
        InputSettings.RemoveAll();

        InputSettings.AddTitle(Locale.InputSettings, true);
        UISettings.AddTitle(Locale.UISettings, true);
        CaptureSettings.AddTitle(Locale.CaptureSettings, true);


        var text = ApplicationConstants.IsCudaBuild ? Locale.SwitchToDirectML : Locale.SwitchToCuda;
        UISettings.AddButton(text,
            button =>
            {
                button.Reader.Click += async (s, e) =>
                {
                    var releaseManager = new GithubManager();
                    var task = releaseManager.GetAvailableReleasesAsync(Constants.RepoOwner, Constants.RepoName);
                    var releases = await task;
                    var release = releases.FirstOrDefault(x => Version.Parse(x.TagName) == ApplicationConstants.ApplicationVersion);
                    if (release is not null)
                    {
                        var manager = new UpdateManager();
                        manager.SetRelease(release, !ApplicationConstants.IsCudaBuild);
                        var dialog = new UpdateDialog(manager);
                        dialog.ApplyButton.Content = text;
                        dialog.TitleLabel.Text = text;
                        dialog.HeaderLabel.Visibility = Visibility.Collapsed;
                        dialog.Height = 170;
                        dialog.ReleaseInfo.Visibility = Visibility.Collapsed;
                        dialog.Owner = this;
                        dialog.ShowDialog();
                    }
                };
            }).WithInfo(Locale.SwitchBuildInfo);
        UISettings.AddDropdown(Locale.Language, CultureInfo.CurrentUICulture, Cultures.All, culture =>
        {
            if (_uiCreated)
            {
                AppConfig.Current.Language = culture.Name;
                CultureInfo.CurrentUICulture = culture;
                OnPropertyChanged(nameof(Texts));
                CreateUI();
            }
        }, toStringFn: info => info.EnglishName).WithInfo(Locale.LanguageInfo);

        // Accent colour is freely pickable now; the named palettes survive only as quick-fill swatches.
        var accentSwatches = ThemePalette.ByMode(false).Select(p => p.AccentColor).ToArray();

        var accentPicker = UISettings.AddColorChanger(Locale.AccentColor).WithInfo(Locale.AccentColorInfo);
        accentPicker.BindTo(() => AppConfig.Current.AccentColorValue);
        accentPicker.SetSwatches(accentSwatches);
        accentPicker.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(AColorChanger.Color))
                PowerAim.UI.Theme.ThemeManager.Apply();
        };

        var activeAccentPicker = UISettings.AddColorChanger(Locale.AccentColorWhenActive).WithInfo(Locale.AccentColorWhenActiveInfo);
        activeAccentPicker.BindTo(() => AppConfig.Current.ActiveAccentColorValue);
        activeAccentPicker.SetSwatches(accentSwatches);
        activeAccentPicker.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(AColorChanger.Color))
                PowerAim.UI.Theme.ThemeManager.Apply();
        };

        UISettings.AddDropdown<AppThemeMode>(Locale.ThemeMode, AppConfig.Current.ThemeMode, mode =>
        {
            if (Config is not null)
                Config.ThemeMode = mode;
            PowerAim.UI.Theme.ThemeManager.Apply();
        }).WithInfo(Locale.ThemeModeInfo);

        UISettings.AddToggle(Locale.UITopMost).WithInfo(Locale.UITopMostInfo).BindTo(() => AppConfig.Current.ToggleState.UITopMost);
        UISettings.AddToggle(Locale.ShowHelpTexts).WithInfo(Locale.ShowHelpTextsInfo).BindTo(() => AppConfig.Current.ToggleState.ShowHelpTexts);
        UISettings.AddToggle(Locale.ShowToggleNotifications)
            .InitWith(t => t.WithInfo(Locale.ShowToggleNotificationsTooltip))
            .BindTo(() => AppConfig.Current.ToggleState.ShowToggleNotifications);
        UISettings.AddToggle(Locale.RequireGlobalActiveForKeybinds)
            .InitWith(t => t.WithInfo(Locale.RequireGlobalActiveForKeybindsTooltip))
            .BindTo(() => AppConfig.Current.ToggleState.RequireGlobalActiveForKeybinds);

        // Application debug logging — feature flips, model load/switch, exceptions → %LocalAppData%\PowerAim\logs
        var debugLogToggle = UISettings.AddToggle(Locale.EnableDebugLogging).WithInfo(Locale.EnableDebugLoggingInfo);
        debugLogToggle.BindTo(() => AppConfig.Current.ToggleState.EnableDebugLogging);
        UISettings.AddButton(Locale.OpenDebugLogPanel).WithInfo(Locale.OpenDebugLogPanelInfo).Reader.Click += (s, e) =>
            PowerAim.UI.Visuality.DebugLogPanel.ShowSingleton(this);

        var hideCaptureToggle = UISettings.AddToggle(Locale.HideUIFromCapture).WithInfo(Locale.HideUIFromCaptureInfo);
        hideCaptureToggle.BindTo(() => AppConfig.Current.ToggleState.HideUIFromCapture);
        hideCaptureToggle.Changed += (s, e) =>
        {
            if (!e.Value)
            {
                var result = MessageDialog.Show(
                    Locale.DisableCaptureProtectionWarning,
                    Locale.DisableCaptureProtectionTitle,
                    MessageDialog.DialogButtons.YesNo,
                    MessageDialog.DialogIcon.Warning,
                    owner: this,
                    defaultResult: MessageDialog.DialogResult.No);
                if (result != MessageDialog.DialogResult.Yes)
                {
                    AppConfig.Current.ToggleState.HideUIFromCapture = true;
                    hideCaptureToggle.Checked = true;
                    return;
                }
            }
            PowerAim.Class.Native.CaptureExclusion.ApplyCaptureExclusionToAllWindows();
            AppConfig.Current.Save();
        };
        UISettings.AddSeparator();

        CaptureSettings.AddToggle(Locale.CollectDataWhilePlaying).WithInfo(Locale.CollectDataWhilePlayingInfo).BindTo(() => AppConfig.Current.ToggleState.CollectDataWhilePlaying);
        CaptureSettings.AddToggle(Locale.AutoLabelData).WithInfo(Locale.AutoLabelDataInfo).BindTo(() => AppConfig.Current.ToggleState.AutoLabelData);


        CaptureSettings.AddSlider(Locale.AIMinimumConfidence, $"{Locale.PercentSign} {Locale.Confidence}", 1, 1, 1, 100).WithInfo(Locale.AIMinimumConfidenceInfo).BindTo(() => AppConfig.Current.SliderSettings.AIMinimumConfidence).Slider.PreviewMouseLeftButtonUp += (sender, e) =>
        {
            switch (AppConfig.Current.SliderSettings.AIMinimumConfidence)
            {
                case >= 95:
                    new NoticeBar(Locale.MaxConfidenceWarning, 10000).Show();
                    break;
                case <= 35:
                    new NoticeBar(Locale.MinConfidenceWarning, 10000).Show();
                    break;
            }
        };
        CaptureSettings.AddToggleWithKeyBind(Locale.EnsureCapturedProcessForeground, nameof(Locale.EnsureCapturedProcessForeground), BindingManager).WithInfo(Locale.EnsureCaptureForegroundInfo).BindTo(() => AppConfig.Current.ToggleState.EnsureCaptureForeground);
        CaptureSettings.AddToggleWithKeyBind(Locale.ShowCapturedArea, nameof(Locale.ShowCapturedArea), BindingManager).WithInfo(Locale.ShowCapturedAreaInfo).BindTo(() => AppConfig.Current.ToggleState.ShowCapturedArea);
        CaptureSettings.AddColorChanger(Locale.CapturedAreaBorderColor).WithInfo(Locale.CapturedAreaBorderColorInfo).BindTo(() => AppConfig.Current.ColorState.CapturedAreaBorderColor);
        CaptureSettings.AddSeparator();

        // Movement Method dropdown — custom-built so we can:
        //   • render a device icon (mouse 🖱 / gamepad 🎮) next to each entry, matching the
        //     AKeyChanger device-icon convention,
        //   • disable the "Gamepad" entry when no working virtual gamepad sender exists, so the
        //     user can't pick a non-functional option.
        // Replaces both the old generic-enum dropdown AND the standalone "Use controller for aim"
        // toggle — those two were redundant.
        var movementDropdown = new global::PowerAim.UI.UILibrary.ADropdown(Locale.MouseMovementMethod);
        InputSettings.Add(movementDropdown).WithInfo(Locale.MouseMovementMethodInfo);

        // Same list as the title-bar picker; both follow the config. Filling must not pick anything (the
        // combo box selects its first entry by itself), or the saved method is lost on every start.
        Action? refreshGamepadHint = null;
        PowerAim.UI.UILibrary.MovementMethodPicker.Fill(movementDropdown.DropdownBox, PickMovementMethodAsync);
        movementDropdown.DropdownBox.SelectionChanged += (_, _) => refreshGamepadHint?.Invoke();

        // Gamepad hint: only shown while Movement Method = Gamepad. Tells the user which send mode
        // is currently active (ViGEm / DualShock4 / Titan Two / …) and offers a one-click shortcut to
        // the Gamepad page so they can reconfigure it without hunting through the menu.
        var gamepadHint = InputSettings.Add<System.Windows.Controls.StackPanel>(p =>
        {
            p.Orientation = System.Windows.Controls.Orientation.Vertical;
            p.Margin = new Thickness(10, 0, 0, 8);
        });
        var sendModeLabel = gamepadHint.Add<System.Windows.Controls.TextBlock>(t =>
        {
            t.TextWrapping = TextWrapping.Wrap;
            t.FontSize = 12;
            t.Margin = new Thickness(2, 0, 0, 4);
            t.Foreground = PowerAim.Extensions.PowerAimUIExtensions.LookupBrush("FluentTextSecondary", ApplicationConstants.Foreground);
        });
        gamepadHint.AddButton(Locale.OpenGamepadSettings, b => b.Reader.Click += (_, _) => _ = NavigateTo(nameof(GamepadSettings)));

        refreshGamepadHint = () =>
        {
            bool show = AppConfig.Current.DropdownState.MouseMovementMethod == MouseMovementMethod.Gamepad;
            gamepadHint.Visibility = show ? Visibility.Visible : Visibility.Collapsed;
            if (show)
                sendModeLabel.Text = Locale.CurrentGamepadSendMode.FormatWith(
                    AppConfig.Current.DropdownState.GamepadSendMode.ToDescriptionString());
        };
        refreshGamepadHint();

        InputSettings.AddSlider(Locale.GamepadMinimumLT, "LT", 0.1, 0.1, 0.1, 1).WithInfo(Locale.GamepadMinimumLTInfo).BindTo(() => AppConfig.Current.SliderSettings.GamepadMinimumLT);
        InputSettings.AddSlider(Locale.GamepadMinimumRT, "RT", 0.1, 0.1, 0.1, 1).WithInfo(Locale.GamepadMinimumRTInfo).BindTo(() => AppConfig.Current.SliderSettings.GamepadMinimumRT);

        InputSettings.AddCredit(Locale.FireMaxDelay, Locale.FireDelayInfo.FormatWith(Environment.NewLine));
        InputSettings.AddSlider(Locale.FireMaxDelay, Locale.Seconds, 0.01, 0.1, 0.00, 2).WithInfo(Locale.FireMaxDelayInfo).BindTo(() => AppConfig.Current.SliderSettings.FirePressDelay);
        InputSettings.AddSeparator();

    }


    /// <summary>
    ///     Set the movement method from the settings dropdown or the title-bar picker. A controller pick without a
    ///     ready virtual pad warns first; a driver-based method that doesn't load falls back to Mouse Event.
    /// </summary>
    internal async Task PickMovementMethodAsync(MouseMovementMethod method)
    {
        // Gamepad pick + nothing connected → warn the user and offer to navigate to the
        // Gamepad page so they can wire it up. We DO commit the selection either way so
        // their intent survives the navigation; once a sender comes online,
        // InputSender.GamepadAimActive flips true automatically.
        if (method == MouseMovementMethod.Gamepad
            && !PowerAim.Input.InputSender.GamepadAimAvailable)
        {
            var res = MessageDialog.Show(
                Locale.GamepadNotReadyMessage,
                Locale.GamepadNotReady,
                MessageDialog.DialogButtons.YesNo,
                MessageDialog.DialogIcon.Warning,
                owner: this,
                defaultResult: MessageDialog.DialogResult.Yes);
            if (res == MessageDialog.DialogResult.Yes)
                _ = NavigateTo(nameof(GamepadSettings));
        }

        AppConfig.Current.DropdownState.MouseMovementMethod = method;
        if ((method == MouseMovementMethod.LGHUB && !new LGHubMain().Load())
            || (method == MouseMovementMethod.RazerSynapse && !await RZMouse.Load())
            || (method == MouseMovementMethod.ddxoft && !await DdxoftMain.Load()))
        {
            AppConfig.Current.DropdownState.MouseMovementMethod = MouseMovementMethod.MouseEvent;
        }
    }


    // ============================================================================ ABOUT ====

    private sealed record ReleaseInfo(string Tag, DateTime Published, string HtmlUrl, int TotalDownloads);

    private List<ReleaseInfo>? _cachedReleases;
    private bool _releasesFetchAttempted;
    private bool _aboutPageWired;

    /// <summary>
    ///     Hooks the About page so the releases list gets fetched lazily on first visit (instead
    ///     of paying the API round-trip at startup for users who never open About). Safe to call
    ///     multiple times — idempotent via <see cref="_aboutPageWired"/>.
    /// </summary>
    private void WireAboutPage()
    {
        if (_aboutPageWired) return;
        _aboutPageWired = true;
        if (AboutMenu == null) return;
        AboutMenu.IsVisibleChanged += (_, e) =>
        {
            if ((bool)e.NewValue) RefreshReleasesAsync();
        };
    }

    /// <summary>
    ///     Re-renders the releases card. Triggers a one-shot API fetch on first call and re-renders
    ///     the cached data on every subsequent call (so language-change rebuilds re-localize the
    ///     "X downloads" / "Open on GitHub" labels without re-hitting the API).
    /// </summary>
    private void RefreshReleasesAsync()
    {
        if (ReleasesPanel == null) return;
        if (_cachedReleases is not null) { BuildReleaseRows(_cachedReleases); return; }
        if (_releasesFetchAttempted) return;
        _releasesFetchAttempted = true;
        ReleasesStatus.Text = Locale.AboutReleasesLoading;
        ReleasesStatus.Visibility = Visibility.Visible;
        _ = LoadReleasesAsync();
    }

    private async Task LoadReleasesAsync()
    {
        try
        {
            // Route through CachingHttpClient: 1-hour disk cache + stale-cache fallback on a
            // rate-limit/network error, so the About → Releases list survives GitHub's anonymous
            // limit instead of showing "too many requests". (Still session-cached via _cachedReleases.)
            using var http = new Core.CachingHttpClient(TimeSpan.FromHours(1));
            // GitHub's API rejects requests without a User-Agent.
            http.DefaultRequestHeaders.UserAgent.ParseAdd("PowerAim");
            var json = await http.GetAsync(ApplicationConstants.ReleasesApiUrl);

            var releases = new List<ReleaseInfo>();
            using var doc = System.Text.Json.JsonDocument.Parse(json);
            foreach (var el in doc.RootElement.EnumerateArray())
            {
                string tag = el.TryGetProperty("tag_name", out var t) ? (t.GetString() ?? "") : "";
                string url = el.TryGetProperty("html_url", out var u) ? (u.GetString() ?? "") : "";
                DateTime published = el.TryGetProperty("published_at", out var p) && DateTime.TryParse(p.GetString(), out var dt)
                    ? dt : DateTime.MinValue;
                int total = 0;
                if (el.TryGetProperty("assets", out var assets) && assets.ValueKind == System.Text.Json.JsonValueKind.Array)
                    foreach (var a in assets.EnumerateArray())
                        if (a.TryGetProperty("download_count", out var dc) && dc.TryGetInt32(out var n))
                            total += n;
                releases.Add(new ReleaseInfo(tag, published, url, total));
            }
            _cachedReleases = releases;
            Dispatcher.Invoke(() => BuildReleaseRows(releases));
        }
        catch (Exception ex)
        {
            Dispatcher.Invoke(() =>
            {
                ReleasesStatus.Text = string.Format(Locale.AboutReleasesErrorFormat, ex.Message);
                ReleasesStatus.Visibility = Visibility.Visible;
            });
        }
    }

    /// <summary>
    ///     Build one row per release: tag (semibold) + published date + total download count +
    ///     "Open on GitHub" button. Total downloads is the sum across every asset (DirectML zip,
    ///     CUDA zip, Installer.exe, …) so users see the real reach of each release.
    /// </summary>
    private void BuildReleaseRows(List<ReleaseInfo> releases)
    {
        ReleasesPanel.Children.Clear();
        if (releases.Count == 0)
        {
            ReleasesStatus.Text = Locale.AboutReleasesEmpty;
            ReleasesStatus.Visibility = Visibility.Visible;
            return;
        }
        ReleasesStatus.Visibility = Visibility.Collapsed;

        foreach (var r in releases)
        {
            var row = new Border
            {
                Padding = new Thickness(10, 6, 8, 6),
                Margin = new Thickness(0, 0, 0, 4),
                CornerRadius = new CornerRadius(4),
                Background = (System.Windows.Media.Brush)FindResource("FluentSurface2"),
                BorderBrush = (System.Windows.Media.Brush)FindResource("FluentStroke"),
                BorderThickness = new Thickness(1),
            };
            var grid = new Grid();
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(110) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            var tag = new TextBlock
            {
                Text = "v" + r.Tag,
                FontFamily = new System.Windows.Media.FontFamily("Segoe UI Variable Text"),
                FontWeight = FontWeights.SemiBold,
                FontSize = 13,
                Foreground = (System.Windows.Media.Brush)FindResource("FluentTextPrimary"),
                VerticalAlignment = VerticalAlignment.Center,
            };
            Grid.SetColumn(tag, 0);
            grid.Children.Add(tag);

            var date = new TextBlock
            {
                Text = r.Published == DateTime.MinValue ? "" : r.Published.ToString("yyyy-MM-dd"),
                FontFamily = new System.Windows.Media.FontFamily("Segoe UI Variable Small"),
                FontSize = 11,
                Foreground = (System.Windows.Media.Brush)FindResource("FluentTextTertiary"),
                VerticalAlignment = VerticalAlignment.Center,
            };
            Grid.SetColumn(date, 1);
            grid.Children.Add(date);

            var dl = new TextBlock
            {
                Text = string.Format(Locale.AboutDownloadsFormat, r.TotalDownloads.ToString("N0")),
                FontFamily = new System.Windows.Media.FontFamily("Cascadia Mono,Consolas"),
                FontSize = 11,
                Foreground = (System.Windows.Media.Brush)FindResource("FluentAccent"),
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(0, 0, 12, 0),
            };
            Grid.SetColumn(dl, 2);
            grid.Children.Add(dl);

            var open = new Button
            {
                Content = new TextBlock
                {
                    Text = "", // pop-out glyph
                    FontFamily = new System.Windows.Media.FontFamily("Segoe Fluent Icons,Segoe MDL2 Assets"),
                    FontSize = 11,
                },
                Padding = new Thickness(8, 4, 8, 4),
                VerticalAlignment = VerticalAlignment.Center,
                Tag = r.HtmlUrl,
                ToolTip = Locale.OpenOnGitHub,
            };
            open.SetResourceReference(StyleProperty, "FluentStandardButton");
            open.Click += (s, _) =>
            {
                if (s is FrameworkElement fe && fe.Tag is string url && !string.IsNullOrWhiteSpace(url))
                    OpenUrl(url);
            };
            Grid.SetColumn(open, 3);
            grid.Children.Add(open);

            row.Child = grid;
            ReleasesPanel.Children.Add(row);
        }
    }

    private void AboutLink_RequestNavigate(object sender, System.Windows.Navigation.RequestNavigateEventArgs e)
    {
        OpenUrl(e.Uri?.ToString() ?? "");
        e.Handled = true;
    }

    private void OpenWebsite_Click(object sender, RoutedEventArgs e)
        => OpenUrl(ApplicationConstants.WebsiteUrl);

    private void OpenContactWidget_Click(object sender, RoutedEventArgs e)
        => ConnectWindow.Show("contact", Locale.AboutContact, this);

    private void OpenSupportWidget_Click(object sender, RoutedEventArgs e)
        => ConnectWindow.Show("support", Locale.AboutSupport, this);

    private void OpenReleasesOnGitHub_Click(object sender, RoutedEventArgs e)
        => OpenUrl(ApplicationConstants.ReleasesUrl);

    private static void OpenUrl(string url)
    {
        if (string.IsNullOrWhiteSpace(url)) return;
        try
        {
            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo
            {
                FileName = url,
                UseShellExecute = true,
            });
        }
        catch { /* user has no default browser / blocked — silently ignore */ }
    }

    private void LoadCreditsMenu()
    {
        CreditsPanel.RemoveAll();
    }

    public async Task LoadStoreMenu()
    {
        // Fork must be first — it is the tie-break winner when commit dates collide
        // (see FileManager.RetrieveAndMergeFromRepos).
        (string owner, string repo, string subPath)[] repos =
        [
            (ApplicationConstants.RepoOwner, ApplicationConstants.RepoName, "models"),
            (ApplicationConstants.UpstreamRepoOwner, ApplicationConstants.UpstreamRepoName, "models"),
        ];

        (string owner, string repo, string subPath)[] configRepos =
        [
            (ApplicationConstants.RepoOwner, ApplicationConstants.RepoName, "configs"),
        ];

        try
        {
            Task models = FileManager.RetrieveAndMergeFromRepos(repos, Constants.ModelsBasePath, _availableModels);
            Task configs = FileManager.RetrieveAndMergeFromRepos(configRepos, Constants.ConfigBasePath, _availableConfigs);

            await Task.WhenAll(models, configs);
            FillMenus();
        }
        catch (Exception e)
        {
            new NoticeBar(e.Message, 10000).Show();
            return;
        }

        Application.Current.Dispatcher.Invoke(() =>
        {
            DownloadGateway(ModelStoreScroller, _availableModels, "models");
            DownloadGateway(ConfigStoreScroller, _availableConfigs, "configs");
        });
    }

    private void DownloadGateway(StackPanel Scroller, Dictionary<string, GitHubFile> entries, string folder)
    {
        Application.Current.Dispatcher.Invoke(() =>
        {
            Scroller.Children.Clear();

            if (entries.Count > 0)
            {
                foreach (var entry in entries)
                {
                    // Pass the resolved download URL so the click hits whichever repo (fork or
                    // upstream) actually owns the freshest copy of this filename.
                    ADownloadGateway gateway = new(entry.Key, folder, entry.Value.DownloadUrl);
                    Scroller.Children.Add(gateway);
                }
            }
            else
            {
                LackOfConfigsText.Visibility = Visibility.Visible;
                LackOfModelsText.Visibility = Visibility.Visible;
            }
        });
    }

    #endregion Menu Loading
}
