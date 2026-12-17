using System.Globalization;
using System.IO;
using System.Reflection;
using PowerAim.Config;
using PowerAim.Core;

namespace PowerAim.Remote;

public enum RemoteKind { Toggle, Slider, Command }

/// <summary>
///     One thing a device can read and change. A toggle's value is 0 or 1; a command has no value and runs on
///     <see cref="Set"/>.
/// </summary>
public sealed record RemoteItem(string Id, RemoteKind Kind, string Group, string Title, Func<double> Get, Action<double> Set,
    double Min = 0, double Max = 1, double Step = 1, int Decimals = 0, string Unit = "")
{
    /// <summary>The value as the app shows it.</summary>
    public string Text(double value) => Kind switch
    {
        RemoteKind.Toggle => value != 0 ? "on" : "off",
        RemoteKind.Slider => (value.ToString("F" + Decimals, CultureInfo.InvariantCulture) + " " + Unit).TrimEnd(),
        _ => "",
    };
}

/// <summary>
///     Everything the remote control offers. The toggles and sliders of the settings pages add themselves when
///     they are bound to a setting (<see cref="Register"/>), so the list is what the app shows, with the same
///     titles and ranges. Aim profiles, triggers and configs are read from the loaded config on every call.
/// </summary>
public static class RemoteCatalog
{
    private sealed record Setting(string Section, PropertyInfo Property, RemoteKind Kind, string Title, double Min, double Max,
        double Step, int Decimals, string Unit);

    private static readonly Dictionary<string, Setting> Settings = new();
    private static (DateTime Read, string[] Files) _configs;

    /// <summary>How a command is carried out on the app's side: load this config file.</summary>
    public static Action<string>? LoadConfig { get; set; }

    /// <summary>
    ///     Called by a toggle or slider bound to <paramref name="owner"/>.<paramref name="property"/>. Only
    ///     settings that sit directly in the loaded config are offered (not a profile or trigger being edited).
    /// </summary>
    public static void Register(object? owner, PropertyInfo property, string? title, double min = 0, double max = 1, double step = 1,
        int decimals = 0, string unit = "")
    {
        if (owner is null || string.IsNullOrWhiteSpace(title) || AppConfig.Current is not { } config) return;
        var section = typeof(AppConfig).GetProperties().FirstOrDefault(p =>
            p.GetIndexParameters().Length == 0 && !p.PropertyType.IsValueType && ReferenceEquals(p.GetValue(config), owner));
        if (section is null) return;

        var kind = property.PropertyType == typeof(bool) ? RemoteKind.Toggle : RemoteKind.Slider;
        lock (Settings)
            Settings[$"{section.Name}.{property.Name}"] = new(section.Name, property, kind, title.Trim(), min, max,
                step > 0 ? step : 1, decimals, unit.Trim());
    }

    public static List<RemoteItem> Items()
    {
        var items = new List<RemoteItem>();
        if (AppConfig.Current is not { } config) return items;

        Setting[] settings;
        lock (Settings) settings = [.. Settings.Values];
        foreach (var s in settings.OrderBy(s => s.Kind).ThenBy(s => s.Title, StringComparer.CurrentCultureIgnoreCase))
        {
            // The owner is looked up on every call: loading a config replaces the settings objects.
            object? Owner() => typeof(AppConfig).GetProperty(s.Section)?.GetValue(AppConfig.Current);
            var property = s.Property;
            items.Add(s.Kind == RemoteKind.Toggle
                ? new($"{s.Section}.{property.Name}", RemoteKind.Toggle, Locale.RemoteGroupToggles, s.Title,
                    () => Owner() is { } o && (bool)property.GetValue(o)! ? 1 : 0,
                    v => { if (Owner() is { } o) property.SetValue(o, v != 0); })
                : new($"{s.Section}.{property.Name}", RemoteKind.Slider, Locale.RemoteGroupSliders, s.Title,
                    () => Owner() is { } o ? Convert.ToDouble(property.GetValue(o), CultureInfo.InvariantCulture) : 0,
                    v => { if (Owner() is { } o) property.SetValue(o, Convert.ChangeType(Math.Round(v, s.Decimals), property.PropertyType, CultureInfo.InvariantCulture)); },
                    s.Min, s.Max, s.Step, s.Decimals, s.Unit));
        }

        if (config.AimSettings?.Profiles is { } profiles)
            foreach (var profile in profiles.ToArray())
                items.Add(new($"Aim.{profile.Id}", RemoteKind.Toggle, Locale.RemoteGroupAimProfiles, Named(profile.Name),
                    () => profile.Enabled ? 1 : 0, v => profile.Enabled = v != 0));

        if (config.Triggers is { } triggers)
            foreach (var trigger in triggers.ToArray())
                items.Add(new($"Trigger.{trigger.Id}", RemoteKind.Toggle, Locale.RemoteGroupTriggers, Named(trigger.Name),
                    () => trigger.Enabled ? 1 : 0, v => trigger.Enabled = v != 0));

        if (LoadConfig is { } load)
            foreach (var file in ConfigFiles())
                items.Add(new($"Config.{Path.GetFileName(file)}", RemoteKind.Command, Locale.RemoteGroupConfigs,
                    Path.GetFileNameWithoutExtension(file), () => 0, _ => load(file)));

        return items;
    }

    private static string Named(string? name) => string.IsNullOrWhiteSpace(name) ? "—" : name;

    // ponytail: the folder is listed at most every 5 s; a new config shows up on a device that late.
    private static string[] ConfigFiles()
    {
        if (DateTime.UtcNow - _configs.Read < TimeSpan.FromSeconds(5)) return _configs.Files;
        string[] files = [];
        try
        {
            if (Directory.Exists(Constants.ConfigBasePath))
                files = [.. Directory.GetFiles(Constants.ConfigBasePath, "*.cfg").Order(StringComparer.OrdinalIgnoreCase)];
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
        _configs = (DateTime.UtcNow, files);
        return files;
    }
}
