using System.IO;
using System.Windows;
using PowerAim.AI;
using PowerAim.Config;
using PowerAim.Other;
using PowerAim.UI.Theme;

namespace PowerAim;

/// <summary>
/// Interaction logic for App.xaml
/// </summary>
public partial class App : System.Windows.Application
{
    internal static Stack<string> Logs = new();

    private void Log(string s)
    {
        Logs.Push(s);
    }
    
    /// <summary>Passed by "restart as admin": the new process starts while the old one is still closing.</summary>
    internal const string RestartArgument = "--restart";

    [System.Runtime.InteropServices.DllImport("user32.dll")] private static extern bool AllowSetForegroundWindow(int processId);

    private static EventWaitHandle? _instanceSignal;

    /// <summary>
    ///     One instance per install folder. A second start tells the running one to show its window (it may sit
    ///     in the tray) and ends before anything is initialised.
    /// </summary>
    private void EnsureSingleInstance(string[] args)
    {
        try
        {
            // Named after the install folder: another copy (a debug build next to the installed one) still runs.
            var name = @"Local\" + Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(
                System.Text.Encoding.UTF8.GetBytes(AppContext.BaseDirectory.ToUpperInvariant())))[..32];
            // The user's own SID gets access explicitly; otherwise a normal start could not signal an instance
            // that runs as admin.
            var security = new System.Security.AccessControl.EventWaitHandleSecurity();
            security.AddAccessRule(new System.Security.AccessControl.EventWaitHandleAccessRule(
                System.Security.Principal.WindowsIdentity.GetCurrent().User!,
                System.Security.AccessControl.EventWaitHandleRights.FullControl,
                System.Security.AccessControl.AccessControlType.Allow));
            var signal = _instanceSignal = EventWaitHandleAcl.Create(false, EventResetMode.AutoReset, name, out bool first, security);
            if (!first && !args.Contains(RestartArgument))
            {
                AllowSetForegroundWindow(-1); // this start has the user's focus; let the running instance take it
                signal.Set();
                Environment.Exit(0);
            }
            new Thread(() =>
            {
                while (signal.WaitOne())
                    Dispatcher.BeginInvoke(() => PowerAim.MainWindow.Instance?.ShowFromTray());
            }) { IsBackground = true }.Start();
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException or IOException or WaitHandleCannotBeOpenedException)
        {
            // Without the signal the app simply starts as before.
        }
    }

    protected override void OnStartup(StartupEventArgs e)
    {
        EnsureSingleInstance(e.Args);
        base.OnStartup(e);
        Log("Starting...");
        PowerAim.Class.Native.TimerResolution.Raise();
        
#if UseWinAnonymizer
        WinAnonymizer.Anonymizer.Set(new WinAnonymizer.DefaultAnonymizer());
        Log("Enable Anonymization...");
#endif

        ThemeManager.Initialize();
        // Boot the OCR sampler — it ticks whenever OcrSettings.Enabled is true and
        // gracefully no-ops when no regions are configured or eng.traineddata is missing.
        OcrService.Instance.Start();
        // Best-effort load of the persisted AutoPlay learning model. Failures are silent —
        // the model just starts empty and the recorder fills it over time.
        try { AutoPlayLearningModel.Instance.Load(AppConfig.Current?.AutoPlayLearningSettings?.ModelPath); }
        catch { /* ignored */ }
        // Same for the recorded demonstrations behind the "learned" decision model.
        PowerAim.AI.AutoPlay.DemonstrationStore.Instance.Load(PowerAim.AI.AutoPlay.DemonstrationStore.DefaultPath);
        // Controller-mapping engine: KB↔Pad cross-mapping. Self-gates on profile presence,
        // so booting always is cheap. ViGEm bus driver is only required if the user enables
        // a profile with gamepad targets.
        // The focus watcher polls on a DispatcherTimer: create it here on the UI thread, before the AI
        // loop or the mapping engine first ask for the focused process from their own threads.
        _ = PowerAim.Class.WindowFocusWatcher.Instance;
        PowerAim.Input.Mapping.MappingEngine.Instance.Start();
        PowerAim.Input.RapidFireService.Instance.Start(); // idle until Rapid Fire is switched on
        // Application debug log: feature flips, model switches, exceptions.
        AppDebugLog.InstallHooks();
        // Balanced / power-saver plans clock the hardware down between frames — a common cause of low FPS.
        if (PowerAim.Class.SystemChecks.ActivePowerPlan() is { } plan && PowerAim.Class.SystemChecks.IsThrottlingPowerPlan(plan))
        {
            AppDebugLog.Info("Startup", "Power plan throttles: " + plan);
            Dispatcher.BeginInvoke(new Action(() => new PowerAim.UI.Visuality.NoticeBar(Locale.PowerPlanWarning, 12000).Show()),
                System.Windows.Threading.DispatcherPriority.ApplicationIdle);
        }
        if (AppConfig.Current?.ToggleState?.EnableDebugLogging == true)
            AppDebugLog.Enable(true, "startup");

        // Remote control for control surfaces (off unless switched on in its page).
        PowerAim.Remote.RemoteCatalog.LoadConfig = path => PowerAim.MainWindow.Instance?.LoadConfig(path);
        PowerAim.Remote.RemoteServer.Instance.Apply();

#if NODEMAVEN
        // Opt-in bandwidth sharing. Deferred until the main window is up so the consent screen has an
        // owner. Shown once; shares only if the user agrees. Compiled only when EnableNodeMaven=true.
        Dispatcher.BeginInvoke(new Action(() => PowerAim.Integrations.NodeMavenSupport.Initialize()),
            System.Windows.Threading.DispatcherPriority.ApplicationIdle);
#endif
    }

    protected override void OnExit(ExitEventArgs e)
    {
        // Keep what was recorded this session (or that it was cleared) for the learned decision model.
        if (PowerAim.AI.AutoPlay.DemonstrationStore.Instance.IsDirty)
        {
            try { PowerAim.AI.AutoPlay.DemonstrationStore.Instance.Save(PowerAim.AI.AutoPlay.DemonstrationStore.DefaultPath); }
            catch { /* best effort on shutdown */ }
        }
        try { PowerAim.Remote.RemoteServer.Instance.Dispose(); } catch { }
#if NODEMAVEN
        try { PowerAim.Integrations.NodeMavenSupport.Shutdown(); } catch { }
#endif
        try { PowerAim.Input.RapidFireService.Instance.Stop(); } catch { }
        try { PowerAim.Input.InputSender.Shutdown(); } catch { }
        try { OcrService.Instance.Stop(); } catch { }
        try { PowerAim.Input.Mapping.MappingEngine.Instance.Dispose(); } catch { }
        try { AppDebugLog.Flush(); } catch { }
        base.OnExit(e);
    }

    public string ReadEmbeddedResource(string resourceName)
    {
        var assembly = typeof(App).Assembly;

        string defaultNamespace = typeof(App).Namespace;
        string fullResourceName = $"{defaultNamespace}.{resourceName}";

        using Stream stream = assembly.GetManifestResourceStream(fullResourceName)
            ?? throw new Exception("Resource not found: " + fullResourceName);

        using var reader = new StreamReader(stream);
        return reader.ReadToEnd();
    }
}
