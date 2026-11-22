using System.Collections.ObjectModel;
using Nextended.UI.Input;

namespace PowerAim.Config;

public enum RapidFireMode
{
    /// <summary>Pulses while the key is held.</summary>
    Hold,
    /// <summary>A tap starts the pulsing, the next tap stops it.</summary>
    Toggle,
}

/// <summary>Rapid fire: the keys that turn into a burst of presses. Switched by <see cref="ToggleState.RapidFire"/>.</summary>
public class RapidFireSettings : BaseSettings
{
    public ObservableCollection<StoredInputBinding> Keys
    {
        get;
        set => SetField(ref field, value ?? new());
    } = new();

    public double ShotsPerSecond
    {
        get;
        set => SetField(ref field, Math.Clamp(value, 1, 25));
    } = 10;

    public RapidFireMode Mode
    {
        get;
        set => SetField(ref field, value);
    }
}
