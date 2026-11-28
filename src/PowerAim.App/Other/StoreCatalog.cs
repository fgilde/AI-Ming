using System.Globalization;
using System.IO;
using System.Text.Json;
using System.Text.Json.Nodes;
using PowerAim.Core;

namespace PowerAim.Other;

/// <summary>One game in the store: what its models are called, a picture, and the config that goes with them.</summary>
public sealed class StoreGame
{
    public string Name { get; set; } = "";
    /// <summary>Parts of a model file name that mean "this game" (case-insensitive).</summary>
    public string[] Match { get; set; } = [];
    public string? Image { get; set; }
    /// <summary>The model the game's config is built for.</summary>
    public string? Model { get; set; }
    /// <summary>Suggested minimum confidence in percent; 0 = no suggestion.</summary>
    public int Confidence { get; set; }
    /// <summary>File name of the ready-made config in the repo's <c>configs</c> folder.</summary>
    public string? Config { get; set; }
    public Dictionary<string, string>? About { get; set; }
    public Dictionary<string, string>? ConfigExtras { get; set; }

    /// <summary>The text in the UI language, English when there is no translation.</summary>
    public static string Text(Dictionary<string, string>? texts)
    {
        if (texts == null) return "";
        return texts.TryGetValue(CultureInfo.CurrentUICulture.TwoLetterISOLanguageName, out var own) ? own
            : texts.TryGetValue("en", out var english) ? english : "";
    }
}

/// <summary>
///     What the store knows beyond file names. Lives in the repo as <c>store/catalog.json</c>: the app reads the
///     current one from GitHub and falls back to the copy it was built with, so new games need no release.
/// </summary>
public sealed class StoreCatalog
{
    public List<StoreGame> Games { get; set; } = [];

    /// <summary>The game a model or config file belongs to; the first entry that matches wins.</summary>
    public StoreGame? GameFor(string fileName)
        => Games.FirstOrDefault(g => string.Equals(g.Config, fileName, StringComparison.OrdinalIgnoreCase))
           ?? Games.FirstOrDefault(g => g.Match.Any(m => fileName.Contains(m, StringComparison.OrdinalIgnoreCase)));

    public static StoreCatalog Parse(string json)
        => JsonSerializer.Deserialize<StoreCatalog>(json, new JsonSerializerOptions { PropertyNameCaseInsensitive = true }) ?? new();

    public static StoreCatalog Bundled()
    {
        using var stream = typeof(StoreCatalog).Assembly.GetManifestResourceStream("PowerAim.StoreCatalog.json");
        if (stream == null) return new();
        using var reader = new StreamReader(stream);
        return Parse(reader.ReadToEnd());
    }

    public static async Task<StoreCatalog> LoadAsync()
    {
        try
        {
            using var http = new CachingHttpClient(TimeSpan.FromHours(1));
            http.DefaultRequestHeaders.Add("User-Agent", "PowerAim");
            var remote = Parse(await http.GetAsync(
                $"https://raw.githubusercontent.com/{Constants.RepoOwner}/{Constants.RepoName}/main/store/catalog.json"));
            if (remote.Games.Count > 0) return remote;
        }
        catch { /* offline, or not published yet: the built-in copy is good enough */ }
        return Bundled();
    }
}

/// <summary>Which model a freshly loaded config should run.</summary>
public static class ConfigModel
{
    /// <returns>
    ///     <c>Load</c>: an installed model to load (the one the config last ran, else the one it recommends).
    ///     <c>Missing</c>: the model the config wants but that is not installed, to offer as a download.
    /// </returns>
    public static (string? Load, string? Missing) Pick(string? lastLoaded, string? suggested, Func<string, bool> installed)
    {
        static string? Clean(string? name) => string.IsNullOrWhiteSpace(name) || name == "N/A" ? null : name;
        lastLoaded = Clean(lastLoaded);
        suggested = Clean(suggested);
        if (lastLoaded != null && installed(lastLoaded)) return (lastLoaded, null);
        if (suggested != null && installed(suggested)) return (suggested, null);
        return (null, suggested ?? lastLoaded);
    }
}

/// <summary>A config from the store is written for a game, not for a machine.</summary>
public static class StoreConfig
{
    // Everything that describes THIS machine and its owner rather than the game.
    private static readonly string[] Sections =
    [
        "CaptureSource", "ControllerSettings", "BindingSettings", "FileLocationState", "OllamaSettings", "JevSettings",
        "LayoutConfiguration", "Language", "AccentColorHex", "ActiveAccentColorHex", "ThemeMode", "ColorState",
        "CrosshairSettings", "ControllerMappingProfiles", "UserTools",
    ];

    private static readonly (string Section, string[] Fields)[] Fields =
    [
        ("DropdownState", ["MouseMovementMethod", "GamepadSendMode", "GamepadProcess", "OverlayDrawingMethod"]),
        ("AISettings", ["InferenceGpuDeviceId", "PreferredExecutionProvider", "Precision"]),
        ("ToggleState", ["UITopMost", "HideUIFromCapture", "ShowHelpTexts", "ShowToggleNotifications", "AutoHideController", "LGHubMouseMovement"]),
        ("SliderSettings", ["GamepadMinimumLT", "GamepadMinimumRT", "MaxInferenceFPS"]),
    ];

    /// <summary>
    ///     Keeps the user's own hardware and personal setup (screen, controller, input method, graphics card,
    ///     global keys, look) from <paramref name="currentJson"/> in a downloaded config, so loading it changes
    ///     the game settings and nothing else.
    /// </summary>
    public static string AdoptLocalSetup(string storeJson, string currentJson)
    {
        if (JsonNode.Parse(storeJson) is not JsonObject store || JsonNode.Parse(currentJson) is not JsonObject current)
            return storeJson;

        foreach (var name in Sections)
            if (current[name] is { } value) store[name] = value.DeepClone();
        foreach (var (section, fields) in Fields)
        {
            if (current[section] is not JsonObject from || store[section] is not JsonObject to) continue;
            foreach (var field in fields)
                if (from[field] is { } value) to[field] = value.DeepClone();
        }
        return store.ToJsonString(new JsonSerializerOptions { WriteIndented = true });
    }
}
