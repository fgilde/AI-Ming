using PowerAim.Config;

namespace PowerAim.Class;

/// <summary>
///     Decides whether the AI loop should be paused based on the currently focused window.
///     <para>
///     <b>Goal:</b> stop the bot from moving the mouse / pressing keys while the user is doing
///     something else (alt-tabbed to Discord, configuring PowerAim itself, etc.) without
///     requiring the user to remember to flip GlobalActive every time.
///     </para>
///     <para>
///     <b>Strategy:</b>
///     <list type="number">
///       <item>If <see cref="ActiveProcessSettings.AutoPauseOnFocusLoss"/> is off → never pause.</item>
///       <item>If user has configured at least one <see cref="ActiveProcessSettings.GameProcessPatterns"/>
///             entry → only run when the focused process matches one of those patterns.</item>
///       <item>If no patterns are configured → pause when the focused process is in the
///             built-in <see cref="DefinitelyNotGames"/> list (browsers, terminals, devtools,
///             our own app, …), otherwise active.</item>
///     </list>
///     </para>
///     <para>
///     Purely a query helper — no events / no state mutation. Cheap to call every tick.
///     </para>
/// </summary>
public static class AutoPauseManager
{
    /// <summary>
    ///     Built-in list of process names that are obviously not games. Used when the user
    ///     hasn't configured a custom whitelist.
    /// </summary>
    public static readonly string[] DefinitelyNotGames =
    [
        // browsers
        "chrome", "firefox", "msedge", "opera", "brave", "vivaldi", "iexplore",
        // devtools
        "devenv", "code", "rider", "idea64", "studio64", "pycharm64", "phpstorm64",
        "notepad++", "notepad", "powershell", "pwsh", "windowsterminal", "cmd",
        // chat / productivity
        "slack", "discord", "teams", "zoom", "outlook", "thunderbird",
        // os shell
        "explorer", "taskmgr", "control", "snippingtool", "calc",
        // media
        "vlc", "mpc-hc64", "spotify",
    ];

    /// <summary>
    ///     Should the AI action loop run right now? Returns <c>true</c> by default; only goes
    ///     <c>false</c> when the user has Auto-Pause enabled and the foreground process looks
    ///     like a non-game (or doesn't match the user's whitelist).
    /// </summary>
    public static bool ShouldBeActive()
    {
        var settings = AppConfig.Current?.ActiveProcessSettings;
        if (settings == null || !settings.AutoPauseOnFocusLoss) return true;

        var current = WindowFocusWatcher.Instance.CurrentProcessName;
        if (string.IsNullOrEmpty(current)) return true; // unknown foreground — give user the benefit of the doubt

        // If the user has configured a whitelist, only that whitelist counts.
        if (settings.GameProcessPatterns is { Count: > 0 } patterns)
            return patterns.Any(pattern => ProcessMatcher.Matches(pattern, current));

        // No whitelist configured — fall back to the built-in non-game list.
        if (NotGames.Contains(current))
            return false;
        // Also pause when our own app is foreground (user is configuring).
        if (IsOwnApp(current)) return false;

        return true;
    }

    /// <summary>
    ///     Global Active is on but auto-pause holds the loop (another window has focus). Reported by the AI loop
    ///     so the UI can say why nothing happens: a hint in the app, a faded border and a label on the overlay.
    /// </summary>
    public static bool IsAutoPaused { get; private set; }

    /// <summary>Raised when <see cref="IsAutoPaused"/> changes, on the thread that reported it.</summary>
    public static event EventHandler? StateChanged;

    public static void Report(bool autoPaused)
    {
        if (IsAutoPaused == autoPaused) return;
        IsAutoPaused = autoPaused;
        AppConfig.Current?.ColorState?.OnPropertyChanged(nameof(ColorState.ActiveCapturedAreaBorderBrush));
        StateChanged?.Invoke(null, EventArgs.Empty);
    }

    // ShouldBeActive runs for every frame: the list as a set, and the own process name read once (it cannot
    // change) instead of a new Process object per frame.
    private static readonly HashSet<string> NotGames = new(DefinitelyNotGames, StringComparer.OrdinalIgnoreCase);
    private static readonly string OwnProcessName = ReadOwnProcessName();

    private static string ReadOwnProcessName()
    {
        try
        {
            using var self = System.Diagnostics.Process.GetCurrentProcess();
            return self.ProcessName;
        }
        catch { return ""; }
    }

    private static bool IsOwnApp(string processName)
        => OwnProcessName.Length > 0 && string.Equals(processName, OwnProcessName, StringComparison.OrdinalIgnoreCase);
}
