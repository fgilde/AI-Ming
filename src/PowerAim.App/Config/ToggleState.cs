namespace PowerAim.Config;

public class ToggleState : BaseSettings
{
    public bool AutoPlay
    {
        get;
        set => SetField(ref field, value);
    }

    /// <summary>
    ///     Master switch for <see cref="PowerAim.Other.AppDebugLog"/>.
    ///     When on: every feature enable/disable, model load/switch, and exception is written to
    ///     %LocalAppData%\PowerAim\logs\ and kept in a memory ring for the Debug Log panel.
    /// </summary>
    public bool EnableDebugLogging
    {
        get;
        set
        {
            if (SetField(ref field, value))
            {
                PowerAim.Other.AppDebugLog.Enable(value, "ToggleState.EnableDebugLogging");
            }
        }
    }

    /// <summary>Show the topmost <see cref="PowerAim.UI.Visuality.DebugOverlay"/> with live stats.</summary>
    public bool ShowDebugOverlay
    {
        get;
        set
        {
            if (SetField(ref field, value))
            {
                // Toggle the overlay on/off. Dispatched to UI thread because the WPF Window
                // constructor needs to run there.
                System.Windows.Application.Current?.Dispatcher?.BeginInvoke(new Action(() =>
                    PowerAim.UI.Visuality.DebugOverlay.ShowOrHide(value)));
            }
        }
    }

    /// <summary>
    ///     Show the live "sent input" visualizer (keyboard + mouse + controller diagrams) inside the
    ///     debug overlay. Off by default — it's a deeper diagnostic than the stats readout.
    /// </summary>
    public bool ShowInputVisualizer
    {
        get;
        set => SetField(ref field, value);
    }

    /// <summary>Show the topmost <see cref="PowerAim.UI.Visuality.CrosshairOverlay"/>.</summary>
    public bool ShowCrosshairOverlay
    {
        get;
        set
        {
            if (SetField(ref field, value))
            {
                System.Windows.Application.Current?.Dispatcher?.BeginInvoke(new Action(() =>
                    PowerAim.UI.Visuality.CrosshairOverlay.ShowOrHide(value)));
            }
        }
    }

    /// <summary>
    ///     Show the topmost <see cref="PowerAim.UI.Visuality.OcrRegionsOverlay"/> with a labelled rectangle for
    ///     every enabled OCR region plus its live recognized value. The overlay also has an "edit
    ///     mode" checkbox that makes the rectangles draggable + resizable.
    /// </summary>
    public bool ShowOcrRegionsOverlay
    {
        get;
        set
        {
            if (SetField(ref field, value))
            {
                System.Windows.Application.Current?.Dispatcher?.BeginInvoke(new Action(() =>
                    PowerAim.UI.Visuality.OcrRegionsOverlay.ShowOrHide(value)));
            }
        }
    }

    public bool EnsureCaptureForeground
    {
        get;
        set => SetField(ref field, value);
    }

    public bool ShowCapturedArea
    {
        get;
        set
        {
            if (SetField(ref field, value))
                AppConfig.Current?.ColorState?.OnPropertyChanged(nameof(ColorState.ActiveCapturedAreaBorderBrush));
        }
    } = true;

    public bool AutoHideController
    {
        get;
        set => SetField(ref field, value);
    }

    public bool GlobalActive
    {
        get;
        set => SetField(ref field, value);
    } = false;

    public bool AimAssist
    {
        get;
        set => SetField(ref field, value);
    }

    public bool Predictions
    {
        get;
        set => SetField(ref field, value);
    }

    public bool EMASmoothening
    {
        get;
        set => SetField(ref field, value);
    }

    public bool EnableGunSwitchingKeybind
    {
        get;
        set => SetField(ref field, value);
    }

    public bool AutoTrigger
    {
        get;
        set => SetField(ref field, value);
    } = true;

    public bool RapidFire
    {
        get;
        set => SetField(ref field, value);
    }

    /// <summary>
    ///     When true, the aim/move pipeline drives the virtual Xbox controller's right-stick
    ///     instead of synthesising mouse motion. Only effective when <see cref="PowerAim.Input.GamepadManager.CanSend"/>
    ///     is true (i.e. the user has set up the ViGEm bus and a sender is connected). Reflected
    ///     in the AimConfig UI with auto-gating so the toggle stays disabled until the user has
    ///     a working gamepad sender configured.
    /// </summary>
    public bool UseControllerForAim
    {
        get;
        set => SetField(ref field, value);
    } = false;

    /// <summary>
    ///     Master switch for the controller/keyboard mapping engine. When false, the engine
    ///     resolves no profile (no input is read or synthesized). Bound to a toggle on the
    ///     Mapping page that supports a global hotkey — so the user can flip mapping on/off
    ///     mid-game without alt-tabbing to PowerAim.
    /// </summary>
    public bool MappingActive
    {
        get;
        set => SetField(ref field, value);
    } = false;

    public bool AntiRecoil
    {
        get;
        set => SetField(ref field, value);
    }

    /// <summary>
    ///     The removed global "Smart Neural Anti-Recoil" switch, read from older configs only: Smart Neural is an
    ///     anti-recoil profile engine. <see cref="AppConfig.MigrateSmartNeuralSwitch"/> turns it into a profile
    ///     and clears it, and it is not written back while false.
    /// </summary>
    [System.Text.Json.Serialization.JsonPropertyName("SmartNeuralAntiRecoil")]
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
    public bool LegacySmartNeuralAntiRecoil { get; set; }

    public bool FOV
    {
        get;
        set => SetField(ref field, value);
    }

    public bool DynamicFOV
    {
        get;
        set => SetField(ref field, value);
    }

    public bool Masking
    {
        get;
        set => SetField(ref field, value);
    }

    public bool ShowDetectedPlayer
    {
        get;
        set => SetField(ref field, value);
    }

    public bool ShowSizes
    {
        get;
        set => SetField(ref field, value);
    }

    /// <summary>The ESP outlines the areas of the enabled triggers (see <see cref="AI.EspAreas"/>).</summary>
    public bool ShowTriggerHeadArea
    {
        get;
        set => SetField(ref field, value);
    } = true;

    /// <summary>The ESP outlines the aim region of the aim profile in use.</summary>
    public bool ShowAimArea
    {
        get;
        set => SetField(ref field, value);
    }

    public bool ShowAIConfidence
    {
        get;
        set => SetField(ref field, value);
    } = true;

    public bool ShowTracers
    {
        get;
        set => SetField(ref field, value);
    } = true;

    /// <summary>Overlay: mark the aim point and where it is expected once the moves in flight have landed.</summary>
    public bool ShowPredictedAim
    {
        get;
        set => SetField(ref field, value);
    }

    public bool CollectDataWhilePlaying
    {
        get;
        set => SetField(ref field, value);
    }

    public bool AutoLabelData
    {
        get;
        set => SetField(ref field, value);
    }

    public bool LGHubMouseMovement
    {
        get;
        set => SetField(ref field, value);
    }

    public bool HideUIFromCapture
    {
        get;
        set => SetField(ref field, value);
    } = true;

    public bool ShowHelpTexts
    {
        get;
        set => SetField(ref field, value);
    } = true;

    /// <summary>
    ///     When a toggle is flipped via its global keybind, briefly show a notice bar telling the
    ///     user the new on/off state (so they get feedback without alt-tabbing back to PowerAim).
    /// </summary>
    public bool ShowToggleNotifications
    {
        get;
        set => SetField(ref field, value);
    } = true;

    /// <summary>
    ///     When true, global keybinds (toggle hotkeys, trigger/mapping enable hotkeys, model &amp;
    ///     config switch hotkeys, …) only fire while <see cref="GlobalActive"/> is on. The Global
    ///     Active hotkey itself is always exempt (via <see cref="PowerAim.UI.UILibrary.AKeyChanger.IgnoreGlobalActiveGate"/>)
    ///     so it can still be switched back on. Off by default — keybinds work regardless of Global Active.
    /// </summary>
    public bool RequireGlobalActiveForKeybinds
    {
        get;
        set => SetField(ref field, value);
    } = true;

    /// <summary>Closing the main window only hides it in the tray; the tray menu has the real exit.</summary>
    public bool CloseToTray
    {
        get;
        set => SetField(ref field, value);
    } = true;

    public bool UITopMost
    {
        get;
        set => SetField(ref field, value);
    } = true;

    /// <summary>
    ///     Instead of always aiming at the centre of <see cref="SliderSettings.AimRegion"/>, pick a
    ///     random point inside the region. The point is re-rolled once per aim "session" (each time
    ///     the aim key is freshly held / a new lock starts), NOT every frame — re-rolling per frame
    ///     would fight EMA smoothing and make the crosshair shake. Adds humanisation / reduces the
    ///     always-same-pixel bot tell. Default off.
    /// </summary>
    public bool RandomAimPoint
    {
        get;
        set => SetField(ref field, value);
    }
}