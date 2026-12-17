using System.IO;
using System.Security.Cryptography;
using System.Text.Json;

namespace PowerAim.Remote;

/// <summary>
///     Settings of the remote control. Kept beside the app's other per-user files and not in a config:
///     configs are per game and shared in the store, the token must stay on this machine.
///     The Loupedeck plugin reads this file to find the port and the token.
/// </summary>
public sealed class RemoteSettings
{
    public const int DefaultPort = 47800;

    public bool Enabled { get; set; }
    public int Port { get; set; } = DefaultPort;
    public string Token { get; set; } = NewToken();

    /// <summary>Ids of items that must not be read or changed from outside.</summary>
    public HashSet<string> Blocked { get; set; } = [];

    public static string FilePath => Path.Combine(Config.AppConfig.AppSettingsPath(), "RemoteControl.json");

    public static RemoteSettings Current { get; } = Load(FilePath);

    public static string NewToken() => Convert.ToHexString(RandomNumberGenerator.GetBytes(16)).ToLowerInvariant();

    public static RemoteSettings Load(string path)
    {
        try
        {
            if (File.Exists(path) && JsonSerializer.Deserialize<RemoteSettings>(File.ReadAllText(path)) is { } loaded)
            {
                if (string.IsNullOrWhiteSpace(loaded.Token)) loaded.Token = NewToken();
                if (loaded.Port is < 1024 or > 65535) loaded.Port = DefaultPort;
                return loaded;
            }
        }
        catch (Exception ex) when (ex is IOException or JsonException or UnauthorizedAccessException)
        {
            // Unreadable file: start from defaults (off, new token).
        }
        return new RemoteSettings();
    }

    public void Save(string? path = null) =>
        File.WriteAllText(path ?? FilePath, JsonSerializer.Serialize(this, new JsonSerializerOptions { WriteIndented = true }));
}
