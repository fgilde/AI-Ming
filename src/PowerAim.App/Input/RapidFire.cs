using System.Collections.Concurrent;
using System.Diagnostics;
using System.Windows.Forms;
using Nextended.UI.Input;
using PowerAim.Config;
using PowerAim.Input.Contracts;

namespace PowerAim.Input;

/// <summary>One rapid-fire key: when it pulses and whether the output is down right now.</summary>
public sealed class RapidFirePulse
{
    private bool _wasHeld, _active;
    private double _startMs;

    /// <returns>true/false = the output must be down/up; null = hands off, the key is the user's again.</returns>
    public bool? Step(bool held, bool enabled, RapidFireMode mode, double shotsPerSecond, double nowMs)
    {
        bool pressed = held && !_wasHeld;
        _wasHeld = held;

        bool active = enabled && (mode == RapidFireMode.Hold ? held : _active ^ pressed);
        if (active && !_active) _startMs = nowMs;
        _active = active;
        if (!active) return null;

        double periodMs = 1000.0 / Math.Clamp(shotsPerSecond, 1, 50);
        return (nowMs - _startMs) % periodMs < periodMs / 2;
    }
}

/// <summary>
///     Pulses the configured keys while they are held (or toggled on by a tap). Runs on its own thread, so the
///     rate does not depend on the detection loop. Only while Rapid Fire AND Global Active are on.
///     <para>
///     Gamepad: the virtual pad stops mirroring that control and gets the pulses instead; the physical pad is
///     read separately, so its state stays the truth. Keyboard / mouse: the pulses go out as extra up/down
///     events while the real key stays down, so our own events must not be mistaken for the user's
///     (<see cref="Expect"/>).
///     </para>
/// </summary>
public sealed class RapidFireService
{
    public static RapidFireService Instance { get; } = new();

    private sealed class Slot
    {
        public required StoredInputBinding Key;
        public readonly RapidFirePulse Pulse = new();
        public bool? Sent;
    }

    private readonly Dictionary<string, Slot> _slots = new();
    private readonly ConcurrentDictionary<string, byte> _held = new();
    // Own events still on their way back through the global hook: (id, down?) → how many, and until when.
    private readonly ConcurrentDictionary<(string Id, bool Down), (int Count, long UntilMs)> _expected = new();
    private readonly Stopwatch _clock = Stopwatch.StartNew();
    private InputBindingManager? _hooked;
    private Thread? _thread;
    private volatile bool _running;

    private static string Id(StoredInputBinding key) => $"{key.DeviceName}:{key.Key}";

    public void Start()
    {
        if (_thread != null) return;
        _running = true;
        _thread = new Thread(Loop) { IsBackground = true, Name = "RapidFire" };
        _thread.Start();
    }

    public void Stop()
    {
        _running = false;
        _thread?.Join(200);
        _thread = null;
        ReleaseAll();
    }

    private void Loop()
    {
        while (_running)
        {
            try { Tick(); }
            catch { /* a config being swapped mid-tick: next tick sees the new one */ }
            Thread.Sleep(1);
        }
    }

    private void Tick()
    {
        var config = AppConfig.Current;
        var settings = config?.RapidFireSettings;
        bool enabled = settings != null && config!.ToggleState is { RapidFire: true, GlobalActive: true };
        if (!enabled && _slots.Count == 0) return;
        HookInput();

        var keys = enabled ? settings!.Keys.Where(k => k is { IsValid: true, IsCombo: false }).ToArray() : [];
        foreach (var id in _slots.Keys.Where(id => !keys.Any(k => Id(k) == id)).ToArray())
        {
            Apply(_slots[id], null);
            _slots.Remove(id);
        }

        double now = _clock.Elapsed.TotalMilliseconds;
        foreach (var key in keys)
        {
            string id = Id(key);
            if (!_slots.TryGetValue(id, out var slot)) _slots[id] = slot = new Slot { Key = key };
            slot.Key = key; // the press range may have been edited
            bool held = key.ToGamepadEventArgs() != null ? InputBindingManager.IsHoldingBinding(key) : _held.ContainsKey(id);
            Apply(slot, slot.Pulse.Step(held, true, settings!.Mode, settings.ShotsPerSecond, now));
        }
    }

    private void ReleaseAll()
    {
        foreach (var slot in _slots.Values) Apply(slot, null);
        _slots.Clear();
    }

    private void Apply(Slot slot, bool? want)
    {
        if (want == slot.Sent) return;
        var key = slot.Key;
        if (key.ToGamepadEventArgs() is { } pad)
        {
            if (GamepadManager.GamepadSender is not { CanWork: true } sender) return;
            if (pad.GamepadSlider is { } slider)
            {
                if (want is { } down) sender.SetSliderValue(slider, down ? (byte)255 : (byte)0, GamepadSyncState.Paused);
                else sender.ResumeSync(slider);
            }
            else if (pad.GamepadButton is { } button)
            {
                if (want is { } down) sender.SetButtonState(button, down, GamepadSyncState.Paused);
                else sender.ResumeSync(button);
            }
        }
        else if (want == true || slot.Sent == true) // an up only ever follows our own down
        {
            bool down = want == true;
            Expect(Id(key), down);
            if (key.MouseButton == MouseButtons.Left)
            {
                if (down) MouseManager.LeftDown(force: true); else MouseManager.LeftUp();
            }
            else
                InputSender.SendKeyAsync(key, down ? KeyPressState.Down : KeyPressState.Up).GetAwaiter().GetResult();
        }
        slot.Sent = want;
    }

    // ---- which keyboard / mouse keys the USER holds ----------------------------------------------------

    private void HookInput()
    {
        var manager = InputBindingManager.Instance;
        if (manager == null || ReferenceEquals(manager, _hooked)) return;
        if (_hooked != null)
        {
            _hooked.OnKeyPressed -= OnPressed;
            _hooked.OnKeyReleased -= OnReleased;
        }
        _hooked = manager;
        _held.Clear();
        manager.OnKeyPressed += OnPressed;
        manager.OnKeyReleased += OnReleased;
    }

    private void OnPressed(StoredInputBinding raw) => OnRaw(raw, true);
    private void OnReleased(StoredInputBinding raw) => OnRaw(raw, false);

    private void OnRaw(StoredInputBinding raw, bool down)
    {
        if (raw.ToGamepadEventArgs() != null) return;
        string id = Id(raw);
        if (IsOwn(id, down)) return;
        if (down) _held[id] = 0; else _held.TryRemove(id, out _);
    }

    /// <summary>An event we are about to send; it expires so one that never arrives cannot eat a real press.</summary>
    private void Expect(string id, bool down) =>
        _expected.AddOrUpdate((id, down), _ => (1, _clock.ElapsedMilliseconds + 100),
            (_, old) => ((old.UntilMs > _clock.ElapsedMilliseconds ? old.Count : 0) + 1, _clock.ElapsedMilliseconds + 100));

    private bool IsOwn(string id, bool down)
    {
        bool own = false;
        if (_expected.TryGetValue((id, down), out var e) && e.Count > 0 && e.UntilMs > _clock.ElapsedMilliseconds)
        {
            own = true;
            _expected[(id, down)] = (e.Count - 1, e.UntilMs);
        }
        return own;
    }
}
