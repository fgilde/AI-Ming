#if NODEMAVEN
using System.IO;
using System.Text.Json;
using System.Windows;
using NodeMavenGilde;

namespace PowerAim.Integrations;

/// <summary>
/// Opt-in NodeMaven bandwidth sharing for PowerAim. The whole file compiles only when the build was
/// made with -p:EnableNodeMaven=true; otherwise nothing here exists, no consent screen appears, and the
/// NodeMaven package is not even referenced. Sharing is off until the user agrees on the consent screen,
/// and can be switched off again at any time via <see cref="TurnOff"/> (the switch in the settings).
/// </summary>
internal static class NodeMavenSupport
{
    private sealed class Decision
    {
        public bool Decided { get; set; }
        public bool Enabled { get; set; }
    }

    private static readonly string FilePath =
        Path.Combine(PowerAim.Config.AppConfig.AppSettingsPath(), "nodemaven.json");
    private static readonly object Gate = new();
    private static NodeMaven? _sdk;
    private static Decision _decision = Load();

    /// <summary>Whether the user currently has sharing turned on.</summary>
    public static bool IsEnabled { get { lock (Gate) return _decision.Enabled; } }

    /// <summary>Raised after the user's choice changed, so a settings switch can follow it.</summary>
    public static event Action? Changed;

    /// <summary>
    /// Call once at startup. The first time it shows the consent screen and stores the answer; after
    /// that it just honours the stored choice. Shares nothing unless the user agreed.
    /// </summary>
    public static void Initialize()
    {
        bool decided, enabled;
        lock (Gate) { decided = _decision.Decided; enabled = _decision.Enabled; }
        if (!decided) AskAndApply(Application.Current?.MainWindow);
        else if (enabled) Start();
    }

    /// <summary>
    /// Shows the consent screen and applies the answer. Turning sharing on always goes through here,
    /// also from the settings switch, so it never starts without the user having seen the screen.
    /// </summary>
    public static bool AskAndApply(Window? owner)
    {
        bool accepted = NodeMavenConsentWindow.Ask(owner);
        SetEnabled(accepted);
        return accepted;
    }

    /// <summary>Persists the choice and starts or stops sharing immediately.</summary>
    private static void SetEnabled(bool enabled)
    {
        lock (Gate) { _decision = new Decision { Decided = true, Enabled = enabled }; Save(); }
        if (enabled) Start(); else Stop();
        Changed?.Invoke();
    }

    /// <summary>The opt-out: stops sharing immediately and remembers it.</summary>
    public static void TurnOff() => SetEnabled(false);

    private static void Start()
    {
        try { lock (Gate) { _sdk ??= new NodeMaven(); _sdk.Enable(); } }
        catch (Exception ex) { PowerAim.Other.AppDebugLog.Info("NodeMaven", "enable failed", ex.Message); }
    }

    private static void Stop()
    {
        try { lock (Gate) _sdk?.Disable(); }
        catch (Exception ex) { PowerAim.Other.AppDebugLog.Info("NodeMaven", "disable failed", ex.Message); }
    }

    /// <summary>Call on app exit to stop and release the SDK.</summary>
    public static void Shutdown()
    {
        try { lock (Gate) { _sdk?.Dispose(); _sdk = null; } }
        catch { /* best effort on shutdown */ }
    }

    private static Decision Load()
    {
        try
        {
            if (File.Exists(FilePath))
                return JsonSerializer.Deserialize<Decision>(File.ReadAllText(FilePath)) ?? new Decision();
        }
        catch { /* fall through to a fresh, undecided state */ }
        return new Decision();
    }

    private static void Save()
    {
        try { File.WriteAllText(FilePath, JsonSerializer.Serialize(_decision)); }
        catch { /* a lost preference just re-asks next time */ }
    }
}
#endif
