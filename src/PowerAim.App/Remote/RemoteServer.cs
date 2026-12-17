using System.Collections.Concurrent;
using System.Collections.Specialized;
using System.Globalization;
using System.IO;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace PowerAim.Remote;

public sealed record RemoteLogEntry(DateTime Time, string Request, int Status);

/// <summary>
///     The remote control: a small HTTP server for control surfaces (Loupedeck, Stream Deck) on this machine.
///     It listens on 127.0.0.1 only and every request needs the token.
///     <code>
///     GET  /api/items                      all items with their values
///     POST /api/items/{id}/toggle          a toggle; also runs a command
///     POST /api/items/{id}/set?value=      a toggle (on/off) or a slider (number)
///     POST /api/items/{id}/adjust?steps=   a slider, by its own step
///     POST /api/items/{id}/run             a command
///     GET  /api/events                     server-sent events: "item" on a new value, "catalog" when the list changed
///     </code>
///     The token goes in the header <c>Authorization: Bearer …</c> or in the query as <c>token=</c>.
/// </summary>
public sealed class RemoteServer : IDisposable
{
    private const int LogSize = 50;

    private readonly RemoteSettings _settings;
    private readonly Func<List<RemoteItem>> _items;
    private readonly Action<Action> _onUi;
    private readonly ConcurrentQueue<RemoteLogEntry> _log = new();
    private HttpListener? _listener;
    private CancellationTokenSource? _stop;
    private int _clients;

    public static RemoteServer Instance { get; } = new(RemoteSettings.Current, RemoteCatalog.Items, OnUiThread);

    public RemoteServer(RemoteSettings settings, Func<List<RemoteItem>> items, Action<Action>? onUi = null)
    {
        _settings = settings;
        _items = items;
        _onUi = onUi ?? (action => action());
    }

    public bool Running => _listener?.IsListening == true;

    /// <summary>Why the server could not start (port in use), or null.</summary>
    public string? Error { get; private set; }

    /// <summary>Devices that listen for changes right now.</summary>
    public int Clients => _clients;

    public RemoteLogEntry[] Log => [.. _log];

    public string BaseUrl => $"http://127.0.0.1:{_settings.Port}";

    /// <summary>Starts, stops or restarts the server to match the settings.</summary>
    public void Apply()
    {
        Stop();
        if (!_settings.Enabled) return;

        var listener = new HttpListener();
        listener.Prefixes.Add(BaseUrl + "/");
        try
        {
            listener.Start();
        }
        catch (HttpListenerException ex)
        {
            Error = ex.Message;
            return;
        }
        _listener = listener;
        _stop = new CancellationTokenSource();
        var stop = _stop.Token;
        _ = Task.Run(() => AcceptLoop(listener, stop));
    }

    private void Stop()
    {
        Error = null;
        _stop?.Cancel();
        _stop = null;
        try { _listener?.Close(); } catch (ObjectDisposedException) { }
        _listener = null;
    }

    public void Dispose() => Stop();

    private async Task AcceptLoop(HttpListener listener, CancellationToken stop)
    {
        while (!stop.IsCancellationRequested)
        {
            HttpListenerContext context;
            try { context = await listener.GetContextAsync(); }
            catch (Exception ex) when (ex is HttpListenerException or ObjectDisposedException or InvalidOperationException) { return; }
            _ = Task.Run(() => Handle(context, stop), CancellationToken.None);
        }
    }

    private async Task Handle(HttpListenerContext context, CancellationToken stop)
    {
        var request = context.Request;
        var response = context.Response;
        string[] path = request.Url!.AbsolutePath.Split('/', StringSplitOptions.RemoveEmptyEntries);
        bool get = request.HttpMethod == "GET", post = request.HttpMethod == "POST";
        int status = 200;
        string body;
        try
        {
            // Texts (group names) in the language of the app's window, not of the server's thread.
            var culture = CultureInfo.CurrentUICulture;
            OnUiThread(() => culture = CultureInfo.CurrentUICulture);
            CultureInfo.CurrentUICulture = culture;

            if (!Authorized(request)) (status, body) = (401, Problem("token missing or wrong"));
            else if (get && path is ["api", "events"])
            {
                Remember(request, 200);
                await Events(response, stop);
                return;
            }
            else if (get && path is ["api", "items"]) body = "[" + string.Join(",", Allowed().Select(i => Json(i))) + "]";
            else if (post && path is ["api", "items", var id, var verb])
                (status, body) = Change(Uri.UnescapeDataString(id), verb, request.QueryString);
            else (status, body) = (404, Problem("no such address"));
        }
        catch (Exception ex)
        {
            (status, body) = (500, Problem(ex.Message));
        }

        Remember(request, status);
        try
        {
            byte[] bytes = Encoding.UTF8.GetBytes(body);
            response.StatusCode = status;
            response.ContentType = "application/json; charset=utf-8";
            response.ContentLength64 = bytes.Length;
            await response.OutputStream.WriteAsync(bytes, CancellationToken.None);
            response.Close();
        }
        catch (Exception ex) when (ex is HttpListenerException or IOException or ObjectDisposedException)
        {
            // The device hung up before the answer.
        }
    }

    private bool Authorized(HttpListenerRequest request)
    {
        string? given = request.Headers["Authorization"] is { } header && header.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase)
            ? header[7..].Trim()
            : request.QueryString["token"];
        return given is not null && CryptographicOperations.FixedTimeEquals(Encoding.UTF8.GetBytes(given), Encoding.UTF8.GetBytes(_settings.Token));
    }

    private List<RemoteItem> Allowed() => _items().FindAll(i => !_settings.Blocked.Contains(i.Id));

    private (int Status, string Body) Change(string id, string verb, NameValueCollection query)
    {
        if (Allowed().Find(i => i.Id == id) is not { } item) return (404, Problem("unknown or blocked item"));

        double current = item.Get();
        double? target = (item.Kind, verb) switch
        {
            (RemoteKind.Toggle, "toggle") => current != 0 ? 0 : 1,
            (RemoteKind.Toggle, "set") => query["value"]?.ToLowerInvariant() switch { "on" or "true" or "1" => 1, "off" or "false" or "0" => 0, _ => null },
            (RemoteKind.Slider, "set") => double.TryParse(query["value"], NumberStyles.Float, CultureInfo.InvariantCulture, out double value) ? value : null,
            (RemoteKind.Slider, "adjust") => int.TryParse(query["steps"], out int steps) ? current + steps * item.Step : null,
            (RemoteKind.Command, "run" or "toggle") => 1,
            _ => null,
        };
        if (target is not { } wanted) return (400, Problem($"'{verb}' does not fit this item or its value is missing"));
        if (item.Kind == RemoteKind.Slider) wanted = Math.Clamp(wanted, item.Min, item.Max);

        _onUi(() => item.Set(wanted));
        return (200, Json(item));
    }

    // ponytail: every listening device polls the values 4 times a second and sends what changed; subscribe to
    // the settings' change events instead if many devices or items make that costly.
    private async Task Events(HttpListenerResponse response, CancellationToken stop)
    {
        Interlocked.Increment(ref _clients);
        try
        {
            response.ContentType = "text/event-stream";
            response.Headers["Cache-Control"] = "no-cache";
            response.SendChunked = true;
            var output = response.OutputStream;

            // The values the device starts from, read before it is told that it is connected: a change right
            // after that is then reported.
            var last = new Dictionary<string, (double Value, string Title)>();
            foreach (var item in Allowed()) last[item.Id] = (item.Get(), item.Title);
            await Send(output, "event: hello\ndata: {}\n\n");

            for (int tick = 1; !stop.IsCancellationRequested; tick++)
            {
                await Task.Delay(250, stop);
                var now = new Dictionary<string, (double Value, string Title)>();
                var changed = new StringBuilder();
                try
                {
                    foreach (var item in Allowed())
                    {
                        double value = item.Get();
                        now[item.Id] = (value, item.Title);
                        if (last.TryGetValue(item.Id, out var old) && old.Value != value)
                            changed.Append("event: item\ndata: ").Append(Json(item, value)).Append("\n\n");
                    }
                }
                catch (InvalidOperationException)
                {
                    continue; // a list was edited during the read: the next tick reads it whole
                }

                bool catalog = now.Count != last.Count || now.Any(n => !last.TryGetValue(n.Key, out var old) || old.Title != n.Value.Title);
                last = now;
                if (catalog) await Send(output, "event: catalog\ndata: {}\n\n");
                else if (changed.Length > 0) await Send(output, changed.ToString());
                else if (tick % 40 == 0) await Send(output, ": still here\n\n"); // also notices a device that is gone
            }
        }
        catch (Exception ex) when (ex is HttpListenerException or IOException or ObjectDisposedException or OperationCanceledException)
        {
            // The device hung up, or the server stops.
        }
        finally
        {
            Interlocked.Decrement(ref _clients);
            try { response.Abort(); } catch (ObjectDisposedException) { }
        }
    }

    private static async Task Send(Stream output, string text)
    {
        await output.WriteAsync(Encoding.UTF8.GetBytes(text));
        await output.FlushAsync();
    }

    private void Remember(HttpListenerRequest request, int status)
    {
        _log.Enqueue(new(DateTime.Now, $"{request.HttpMethod} {Uri.UnescapeDataString(request.Url!.AbsolutePath)}", status));
        while (_log.Count > LogSize) _log.TryDequeue(out _);
    }

    private static string Json(RemoteItem item, double? known = null)
    {
        double value = known ?? item.Get();
        return JsonSerializer.Serialize(new
        {
            id = item.Id,
            kind = item.Kind.ToString().ToLowerInvariant(),
            group = item.Group,
            title = item.Title,
            value,
            text = item.Text(value),
            min = item.Min,
            max = item.Max,
            step = item.Step,
        });
    }

    private static string Problem(string message) => JsonSerializer.Serialize(new { error = message });

    private static void OnUiThread(Action action)
    {
        var dispatcher = System.Windows.Application.Current?.Dispatcher;
        if (dispatcher is null || dispatcher.CheckAccess()) action();
        else dispatcher.Invoke(action);
    }
}
