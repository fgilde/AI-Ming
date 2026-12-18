using System.Security.Cryptography;
using System.Text;

namespace PowerAim.Core;

/// <summary>Name of the event a running app waits on; shared so the launcher can find it too.</summary>
public static class SingleInstance
{
    /// <summary>One name per install folder (<paramref name="appDirectory"/> = the app exe's folder).</summary>
    public static string EventName(string appDirectory)
    {
        var dir = Path.TrimEndingDirectorySeparator(Path.GetFullPath(appDirectory)) + Path.DirectorySeparatorChar;
        return @"Local\" + Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(dir.ToUpperInvariant())))[..32];
    }

    /// <summary>Tells a running instance in <paramref name="appDirectory"/> to show itself; false when none runs.</summary>
    public static bool TrySignal(string appDirectory)
    {
        if (!EventWaitHandle.TryOpenExisting(EventName(appDirectory), out var signal)) return false;
        using (signal) return signal.Set();
    }
}
