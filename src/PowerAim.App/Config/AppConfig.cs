using System.Collections.ObjectModel;
using System.IO;
using System.Windows;
using System.Windows.Forms;
using PowerAim.Core;
using PowerAim.AI;
using PowerAim.Input;
using PowerAim.Input.Contracts;
using PowerAim.Types;
using Newtonsoft.Json;
using Nextended.UI.Input;
using Nextended.UI.Input.Gamepad;
using JsonSerializer = System.Text.Json.JsonSerializer;


namespace PowerAim.Config;

public class AppConfig : BaseSettings
{
    
    public const string DefaultConfigPath = $"{Constants.ConfigBasePath}\\Default.cfg";

    /// <summary>
    ///     Walks the loaded JSON and removes every <c>OcrConditionTree</c> /
    ///     <c>AntiOcrConditionTree</c> / <c>ConditionTree</c> property. Used as the fallback path
    ///     when a pre-polymorphism config can't be deserialized because its tree children are
    ///     empty <c>{}</c> objects with no <c>$type</c> discriminator. After stripping, the new
    ///     trees default-construct empty and <see cref="ActionTrigger.EnsureTreeMigrated"/> /
    ///     <see cref="AimDisengageRule.EnsureTreeMigrated"/> re-seed them from the legacy flat
    ///     <c>OcrConditions</c> / <c>RegionName</c> fields.
    /// </summary>
    private static string StripConditionTreesFromJson(string json)
    {
        try
        {
            var root = System.Text.Json.Nodes.JsonNode.Parse(json);
            if (root == null) return json;
            StripPropertyRecursive(root, "OcrConditionTree");
            StripPropertyRecursive(root, "AntiOcrConditionTree");
            StripPropertyRecursive(root, "ConditionTree");
            return root.ToJsonString(new System.Text.Json.JsonSerializerOptions { WriteIndented = true });
        }
        catch
        {
            return json;
        }
    }

    private static void StripPropertyRecursive(System.Text.Json.Nodes.JsonNode node, string propertyName)
    {
        switch (node)
        {
            case System.Text.Json.Nodes.JsonObject obj:
                if (obj.ContainsKey(propertyName)) obj.Remove(propertyName);
                foreach (var kv in obj.ToList())
                    if (kv.Value != null) StripPropertyRecursive(kv.Value, propertyName);
                break;
            case System.Text.Json.Nodes.JsonArray arr:
                foreach (var item in arr)
                    if (item != null) StripPropertyRecursive(item, propertyName);
                break;
        }
    }

    [JsonIgnore]
    public string? Path
    {
        get;
        set
        {
            if (SetField(ref field, value))
                OnPropertyChanged(nameof(EffectiveConfigLabel));
        }
    }

    /// <summary>
    ///     Optional user-facing display name for this config, shown (and inline-editable) in the
    ///     title bar above the source select. When empty, the UI falls back to the config file
    ///     name without extension via <see cref="EffectiveConfigLabel"/>.
    /// </summary>
    public string ConfigLabel
    {
        get;
        set
        {
            if (SetField(ref field, value))
                OnPropertyChanged(nameof(EffectiveConfigLabel));
        }
    } = "";

    /// <summary>
    ///     The label to display: <see cref="ConfigLabel"/> when set, otherwise the current config's
    ///     file name without extension (or "Default" when no path is known yet).
    /// </summary>
    [JsonIgnore]
    public string EffectiveConfigLabel =>
        !string.IsNullOrWhiteSpace(ConfigLabel)
            ? ConfigLabel
            : (!string.IsNullOrEmpty(Path) ? System.IO.Path.GetFileNameWithoutExtension(Path) : "Default");

    public static AppConfig Current { get; private set; }

    public string LastLoadedModel { get; set; } = "N/A";

    public string LastLoadedConfig = "N/A";
    public string SuggestedModelName => SliderSettings.SuggestedModel;
    
    /// <summary>User-chosen accent colour (ARGB hex). Drives the whole theme on top of the neutral base.</summary>
    public string AccentColorHex { get; set; } = ColorToHex(ThemePalette.PurplePalette.AccentColor);

    /// <summary>Accent colour used while the global "active" toggle is on (ARGB hex).</summary>
    public string ActiveAccentColorHex { get; set; } = ColorToHex(ThemePalette.GreenPalette.AccentColor);

    /// <summary><see cref="System.Windows.Media.Color"/> view over <see cref="AccentColorHex"/> for the picker.</summary>
    [JsonIgnore]
    public System.Windows.Media.Color AccentColorValue
    {
        get => HexToColor(AccentColorHex, ThemePalette.PurplePalette.AccentColor);
        set => AccentColorHex = ColorToHex(value);
    }

    [JsonIgnore]
    public System.Windows.Media.Color ActiveAccentColorValue
    {
        get => HexToColor(ActiveAccentColorHex, ThemePalette.GreenPalette.AccentColor);
        set => ActiveAccentColorHex = ColorToHex(value);
    }

    private static string ColorToHex(System.Windows.Media.Color c) => $"#{c.A:X2}{c.R:X2}{c.G:X2}{c.B:X2}";

    private static System.Windows.Media.Color HexToColor(string hex, System.Windows.Media.Color fallback)
    {
        try { return (System.Windows.Media.Color)System.Windows.Media.ColorConverter.ConvertFromString(hex); }
        catch { return fallback; }
    }

    public AppThemeMode ThemeMode { get; set; } = AppThemeMode.System;
    public BindingSettings BindingSettings { get; set; } = new();
    public SliderSettings SliderSettings { get; set; } = new();
    public ToggleState ToggleState { get; set; } = new();
    public MinimizeState MinimizeState { get; set; } = new();
    public DropdownState DropdownState { get; set; } = new();
    public ColorState ColorState { get; set; } = new();
    public AntiRecoilSettings AntiRecoilSettings { get; set; } = new();
    public FileLocationState FileLocationState { get; set; } = new();
    public OllamaSettings OllamaSettings { get; set; } = new();
    public JevSettings JevSettings { get; set; } = new();
    public AISettings AISettings { get; set; } = new();
    public AimSettings AimSettings { get; set; } = new();
    public ControllerSettings ControllerSettings { get; set; } = new();
    public ActiveProcessSettings ActiveProcessSettings { get; set; } = new();
    public CrosshairSettings CrosshairSettings { get; set; } = new();
    public OcrSettings OcrSettings { get; set; } = new();
    public ReplaySettings ReplaySettings { get; set; } = new();
    public AutoPlayLearningSettings AutoPlayLearningSettings { get; set; } = new();
    public RapidFireSettings RapidFireSettings { get; set; } = new();
    public LayoutConfiguration LayoutConfiguration { get; set; } = new();

    public ObservableCollection<ControllerMappingProfile> ControllerMappingProfiles
    {
        get;
        set => SetField(ref field, value);
    } = new();

    /// <summary>
    ///     Which direction the mapping engine should apply right now. Independent of profile
    ///     contents — a single profile can declare button↔key pairs and the user toggles which
    ///     side drives without re-editing the profile.
    /// </summary>
    public MappingDirection MappingDirection
    {
        get;
        set => SetField(ref field, value);
    } = MappingDirection.Both;

    /// <summary>
    ///     Per-game rules that pause aim assist while a HUD OCR reading matches (e.g. "scoped",
    ///     "knife"). Evaluated by <see cref="PowerAim.AI.AimDisengage"/>.
    /// </summary>
    public ObservableCollection<AimDisengageRule> AimDisengageRules
    {
        get;
        set => SetField(ref field, value);
    } = new();

    public ObservableCollection<ActionTrigger> Triggers
    {
        get;
        set => SetField(ref field, value);
    } = new()
    {
        new ActionTrigger()
        {
            Name = "Primary Fire",
            Enabled = true,
            TriggerKeys = [GamepadSlider.LeftTrigger, MouseButtons.Right],
            TriggerKeysOperator = KeyOperator.Or,
            Delay = 0,
            BreakTime = 0,
            ExecutionIntersectionCheck = TriggerCheck.HeadIntersectingCenter,
            ExecutionIntersectionArea = RelativeRect.Default
        },
        new ActionTrigger()
        {
            Name = "Rapid Fire",
            Enabled = false,
            NeedsDetection = false,
            TriggerKeys = [GamepadSlider.LeftTrigger, MouseButtons.Right],
            TriggerKeysOperator = KeyOperator.Or,
            Actions = [MouseButtons.Left, GamepadSlider.RightTrigger],
            Delay = 0,
            BreakTime = 0,
            ExecutionIntersectionCheck = TriggerCheck.None,
        },
        new ActionTrigger()
        {
            Name = "Auto Throw",
            Enabled = false,
            NeedsDetection = true,
            AntiTriggerKeys = [GamepadSlider.LeftTrigger, MouseButtons.Right],
            AntiTriggerKeysOperator = KeyOperator.And,
            Actions = [Keys.O, GamepadButton.RightShoulder],
            Delay = 0,
            BreakTime = 0,
            ExecutionIntersectionCheck = TriggerCheck.IntersectingCenter,
        },
        new ActionTrigger()
        {
            Name = "Ping",
            Enabled = true,
            NeedsDetection = true,
            TriggerKeys = [GamepadSlider.LeftTrigger],
            TriggerKeysOperator = KeyOperator.And,
            Actions = [MouseButtons.Middle, GamepadButton.Up],
            Delay = 0,
            BreakTime = 1,
            ExecutionIntersectionCheck = TriggerCheck.IntersectingCenter,
        },
    };

    /// <summary>Decision models AutoPlay profiles can pick from (built-ins seeded on load, see <see cref="DecisionModelRegistry"/>).</summary>
    public ObservableCollection<DecisionModelDefinition> DecisionModels
    {
        get;
        set => SetField(ref field, value);
    } = new(DecisionModelRegistry.CreateBuiltIns());

    public ObservableCollection<AutoPlayProfile> AutoPlayProfiles
    {
        get;
        set => SetField(ref field, value);
    } = new()
    {
        new AutoPlayProfile
        {
            Name = "FPS Default",
            Enabled = false,
            OllamaModel = "moondream",
            DecisionInterval = 0.5,
            GameContext = "First-person shooter game. Control a player: move, jump, sprint, aim, shoot enemies. Enemies are other players/characters. Move towards objectives, engage enemies when visible, take cover when needed. Be aggressive - keep moving and shooting.",
            Actions = new ObservableCollection<AutoPlayAction>
            {
                new() { Name = "move_forward", Description = "Move forward - use when path is clear or approaching enemies/objectives", Keys = [Keys.W, GamepadButton.Up], ActionType = AutoPlayActionType.Continuous },
                new() { Name = "move_backward", Description = "Move backward - use to retreat from danger or reposition", Keys = [Keys.S, GamepadButton.Down], ActionType = AutoPlayActionType.Continuous },
                new() { Name = "move_left", Description = "Strafe left - use to dodge or circle enemies", Keys = [Keys.A, GamepadButton.Left], ActionType = AutoPlayActionType.Continuous },
                new() { Name = "move_right", Description = "Strafe right - use to dodge or circle enemies", Keys = [Keys.D, GamepadButton.Right], ActionType = AutoPlayActionType.Continuous },
                new() { Name = "sprint", Description = "Sprint faster - combine with movement when covering distance", Keys = [Keys.ShiftKey, GamepadButton.LeftThumb], ActionType = AutoPlayActionType.Modifier },
                new() { Name = "jump", Description = "Jump - use to clear obstacles or gain height advantage", Keys = [Keys.Space, GamepadButton.A], ActionType = AutoPlayActionType.Instant },
                new() { Name = "shoot", Description = "Fire weapon - use when enemy is visible on screen", Keys = [MouseButtons.Left, GamepadSlider.RightTrigger], ActionType = AutoPlayActionType.Continuous },
                new() { Name = "aim", Description = "Aim down sights - use for precision when enemy is at medium/long range", Keys = [MouseButtons.Right, GamepadSlider.LeftTrigger], ActionType = AutoPlayActionType.Modifier },
                new() { Name = "reload", Description = "Reload weapon - use when safe and ammo might be low", Keys = [Keys.R, GamepadButton.X], ActionType = AutoPlayActionType.Instant },
                new() { Name = "crouch", Description = "Crouch - use for cover or stealth", Keys = [Keys.ControlKey, GamepadButton.B], ActionType = AutoPlayActionType.Toggle },
                new() { Name = "interact", Description = "Interact / use / pick up - near doors, items, objectives, or to plant/defuse", Keys = [Keys.E, ((StoredInputBinding)GamepadButton.X).SetMinTime(0.4)], ActionType = AutoPlayActionType.Instant },
                new() { Name = "melee", Description = "Melee attack - when an enemy is point-blank and you're out of ammo or it's faster", Keys = [Keys.V, GamepadButton.RightThumb], ActionType = AutoPlayActionType.Instant },
                new() { Name = "grenade", Description = "Throw a grenade - against grouped enemies or to flush out cover", Keys = [Keys.G, GamepadButton.RightShoulder], ActionType = AutoPlayActionType.Instant },
                new() { Name = "switch_weapon", Description = "Switch weapon - when the current weapon is empty or wrong for the range", Keys = [Keys.Q, GamepadButton.Y], ActionType = AutoPlayActionType.Instant },
            }
        }
    };

    /// <summary>
    ///     User-built custom tools shown on the Tools page (built-in Magnifier/HWID tools are injected
    ///     into the display list at runtime, not persisted here). Each is an action sequence + options
    ///     with its own start keybind. New collection — old configs deserialize this as empty.
    /// </summary>
    public ObservableCollection<CustomTool> UserTools
    {
        get;
        set => SetField(ref field, value ?? new());
    } = new();

    public string? Language
    {
        get;
        set => SetField(ref field, value);
    }

    public CaptureSource CaptureSource
    {
        get;
        set => SetField(ref field, value);
    } = AI.CaptureSource.MainScreen();

    public static AppConfig Load(string? path = null)
    {
        if (path == null)
        {
            path = GetLastConfigPath();
            if(path == null || !File.Exists(path))
                path = DefaultConfigPath;
        }
        try
        {
            if (File.Exists(path))
            {
                SaveLastConfigPath(path);
                string json = LegacyInputBindingMigration.Migrate(File.ReadAllText(path));
                json = LegacyInputBindingMigration.MigrateTriggerMinimums(json);

                try
                {
                    Current = JsonSerializer.Deserialize<AppConfig>(json);
                }
                catch (System.Text.Json.JsonException ex) when (ex.Message.Contains("Deserialization of interface or abstract types"))
                {
                    // Pre-polymorphism configs persisted OcrConditionNode children as empty {}
                    // objects (no type discriminator) — the abstract base can't deserialize them.
                    // Strip every *ConditionTree object from the JSON and retry; the legacy flat
                    // OcrConditions list survives untouched and the migration step below re-seeds
                    // the tree from it. The user loses nothing meaningful because those empty
                    // children carried no data in the first place.
                    Console.WriteLine($"[AppConfig] Stripping legacy abstract-typed condition trees from config: {ex.Message}");
                    json = StripConditionTreesFromJson(json);
                    Current = JsonSerializer.Deserialize<AppConfig>(json);
                }
                Current.Path = path;
                Current.LastLoadedConfig = path;
            }
            else
            {
                Current = new AppConfig();
            }
        }
        catch (Exception ex)
        {
            // A corrupt / forward-incompatible config (e.g. an unknown polymorphic $type from a renamed
            // type or a hand-edited file) must NOT silently vanish: back up the original before falling
            // back to defaults, because the next Save would otherwise overwrite it for good.
            Console.WriteLine($"Error loading configuration: {ex}");
            try
            {
                if (path != null && File.Exists(path))
                    File.Copy(path, path + ".corrupt.bak", overwrite: true);
            }
            catch { /* backup is best-effort */ }
            Current = new AppConfig();
        }
        // Migrations that translate older config schemas into the new shapes. Each MigrateXyz
        // method is idempotent (gated by its own schema-version field) so re-loading the same
        // config doesn't double-seed anything.
        Current.AntiRecoilSettings?.MigrateLegacyIfNeeded();
        Current.MigrateSmartNeuralSwitch();
        Current.ControllerSettings?.MigrateManualOverrideDefault();
        // Seed a Default aim profile from the live aim settings on first load under the profile
        // schema, and repair a dangling/empty active id. Idempotent.
        Current.AimSettings?.MigrateLegacyIfNeeded();
        Current.MigrateGlobalConfidence();

        Current.MigrateDecisionModels();

        // Triggers: migrate the legacy flat OcrConditions list into the new OcrConditionTree
        // (AND group by default). Idempotent — re-running on an already-migrated config is a no-op.
        if (Current.Triggers != null)
            foreach (var t in Current.Triggers) t?.EnsureTreeMigrated();

        // AimDisengageRule: each existing rule had a single (RegionName, Comparison, Value) row;
        // seed each rule's new ConditionTree with that single leaf if it hasn't been migrated yet.
        if (Current.AimDisengageRules != null)
            foreach (var r in Current.AimDisengageRules) r?.EnsureTreeMigrated();

        // Migrate the deprecated ToggleState.UseControllerForAim flag into the unified
        // DropdownState.MouseMovementMethod enum. Old configs persist a separate bool that the
        // UI no longer surfaces — fold it into the new "Gamepad" movement method so users keep
        // their controller-aim setting across the upgrade.
        if (Current.ToggleState?.UseControllerForAim == true
            && Current.DropdownState != null
            && Current.DropdownState.MouseMovementMethod != MouseMovementMethod.Gamepad)
        {
            Current.DropdownState.MouseMovementMethod = MouseMovementMethod.Gamepad;
            // Clear the legacy flag so it doesn't keep re-forcing Gamepad on every load if the
            // user manually changes the method later.
            Current.ToggleState.UseControllerForAim = false;
        }

        ConfigLoaded?.Invoke(null, new EventArgs<AppConfig>(Current));
        Current.RaiseAllPropertiesChanged();
        return Current;
    }

    /// <summary>
    ///     The global "Smart Neural Anti-Recoil" switch is gone; Smart Neural is a profile engine. On its own (no
    ///     profile at all) the switch compensated with Smart Neural, so that config gets an active Smart Neural
    ///     profile. Next to profiles it changed nothing beyond requiring itself for a Smart Neural profile, which
    ///     now works alone. Idempotent: the switch is cleared and not written back.
    /// </summary>
    internal void MigrateSmartNeuralSwitch()
    {
        if (ToggleState is not { LegacySmartNeuralAntiRecoil: true } toggles) return;
        toggles.LegacySmartNeuralAntiRecoil = false;
        if (AntiRecoilSettings is not { Profiles.Count: 0 } antiRecoil) return;
        var profile = new AntiRecoilProfile
        {
            Id = Guid.NewGuid().ToString("N"),
            Name = "Smart Neural",
            Mode = AntiRecoilMode.SmartNeural,
        };
        antiRecoil.Profiles.Add(profile);
        antiRecoil.ActiveProfileId = profile.Id;
    }

    /// <summary>
    ///     The minimum confidence was one global value; now every aim profile, every trigger and the ESP have
    ///     their own. A config that still carries the global value hands it to all of them, so it behaves as
    ///     before. Idempotent: the global value is cleared and not written back.
    /// </summary>
    internal void MigrateGlobalConfidence()
    {
        if (SliderSettings is not { LegacyAIMinimumConfidence: { } confidence } sliders) return;
        sliders.LegacyAIMinimumConfidence = null;
        sliders.ESPMinimumConfidence = confidence;
        if (AimSettings?.Profiles != null)
            foreach (var profile in AimSettings.Profiles) profile.MinConfidence = confidence;
        if (Triggers != null)
            foreach (var trigger in Triggers) trigger.MinConfidence = confidence;
    }

    /// <summary>
    ///     Re-seeds any built-in decision model missing from the saved list and gives legacy Ollama profiles
    ///     a list entry for the vision model they name. Idempotent.
    /// </summary>
    internal void MigrateDecisionModels()
    {
        DecisionModels ??= new();
        DecisionModelRegistry.EnsureBuiltIns(DecisionModels);
        if (AutoPlayProfiles != null)
            DecisionModelRegistry.AdoptLegacyOllamaModels(DecisionModels, AutoPlayProfiles);
    }

    public static void BindToDataContext(FrameworkElement element)
    {
        element.DataContext = Current;
        ConfigLoaded += (sender, e) => element.DataContext = e.Value;
    }

    public void Save(string? path = null)
    {
        path ??= Path ?? DefaultConfigPath;
        Save<AppConfig>(path);
    }

    public static event EventHandler<EventArgs<AppConfig>>? ConfigLoaded;

    private static void SaveLastConfigPath(string path)
    {
        var file = System.IO.Path.Combine(AppSettingsPath(), "LastConfigPath.cfg");
        File.WriteAllText(file, path);
    }

    /// <summary>
    ///     Root of the per-user state (last config, window settings, remote control, ...). Setting the
    ///     environment variable POWERAIM_PROFILE_DIR redirects it, so a test run can start like a first
    ///     install without touching the real profile.
    /// </summary>
    internal static string ProfileRoot() =>
        Environment.GetEnvironmentVariable("POWERAIM_PROFILE_DIR") is { Length: > 0 } dir
            ? dir
            : Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);

    internal static string AppSettingsPath()
    {
        var folderPath = System.IO.Path.Combine(ProfileRoot(), "AI-M");
        Directory.CreateDirectory(folderPath);
        return folderPath;
    }

    private static string? GetLastConfigPath()
    {
        var file = System.IO.Path.Combine(AppSettingsPath(), "LastConfigPath.cfg");
        return File.Exists(file) ? File.ReadAllText(file) : null;
    }

}
