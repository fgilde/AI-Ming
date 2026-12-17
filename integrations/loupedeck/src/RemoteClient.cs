using System.Collections.Concurrent;
using System.Net.Http.Headers;
using System.Text.Json;

namespace Loupedeck.PowerAimPlugin;

/// <summary>One thing the app offers: a toggle, a slider or a command.</summary>
public sealed record RemoteItem(string Id, string Kind, string Group, string Title, double Value, string Text);

/// <summary>
///     The connection to the app's remote control. Port and token come from the file the app keeps for
///     them, so there is nothing to set up. While the app is off or its remote control is switched off, it
///     tries again every two seconds and the last known items stay available for the button layout.
/// </summary>
public sealed class RemoteClient : IDisposable
{
    private static readonly string SettingsFile = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "AI-M", "RemoteControl.json");
    private static readonly JsonSerializerOptions Json = new() { PropertyNameCaseInsensitive = true };

    private readonly HttpClient _http = new() { Timeout = Timeout.InfiniteTimeSpan };
    private readonly CancellationTokenSource _stop = new();
    private readonly ConcurrentDictionary<string, RemoteItem> _items = new();
    private string _baseUrl = "";

    /// <summary>The list of items changed (also on connect).</summary>
    public event Action? CatalogChanged;

    /// <summary>The value of this item changed.</summary>
    public event Action<string>? ItemChanged;

    /// <summary>Connected or not; the text says why not.</summary>
    public event Action<bool, string>? StatusChanged;

    public bool Connected { get; private set; }

    public IReadOnlyCollection<RemoteItem> Items => (IReadOnlyCollection<RemoteItem>)_items.Values;

    public RemoteItem? Find(string? id) => id is not null && _items.TryGetValue(id, out var item) ? item : null;

    /// <summary>The items as text, to keep them over a restart of the plugin service.</summary>
    public string Export() => JsonSerializer.Serialize(_items.Values);

    public void Import(string json)
    {
        try
        {
            foreach (var item in JsonSerializer.Deserialize<RemoteItem[]>(json, Json) ?? []) _items[item.Id] = item;
        }
        catch (JsonException) { }
    }

    public void Start() => _ = Task.Run(Run);

    public void Dispose()
    {
        _stop.Cancel();
        _http.Dispose();
    }

    public void Toggle(string id) => Post(id, "toggle");
    public void Adjust(string id, int steps) => Post(id, "adjust?steps=" + steps);
    public void RunCommand(string id) => Post(id, "run");

    private void Post(string id, string verb) => _ = Task.Run(async () =>
    {
        try
        {
            using var response = await _http.PostAsync($"{_baseUrl}/api/items/{Uri.EscapeDataString(id)}/{verb}", null, _stop.Token);
            if (response.IsSuccessStatusCode) Update(await response.Content.ReadAsStringAsync(_stop.Token));
        }
        catch (Exception ex) when (ex is HttpRequestException or OperationCanceledException)
        {
            // Not reachable: the connection loop reports it.
        }
    });

    private async Task Run()
    {
        while (!_stop.IsCancellationRequested)
        {
            string why = "The app is not running.";
            try
            {
                var settings = ReadSettings();
                if (settings is null) why = "The app has not been started yet.";
                else if (!settings.Enabled) why = "Remote control is switched off in the app.";
                else
                {
                    _baseUrl = $"http://127.0.0.1:{settings.Port}";
                    _http.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", settings.Token);
                    await Listen();
                }
            }
            catch (Exception ex) when (ex is HttpRequestException or IOException or JsonException or OperationCanceledException)
            {
                if (ex is HttpRequestException { StatusCode: System.Net.HttpStatusCode.Unauthorized }) why = "The app refused the token.";
            }

            if (_stop.IsCancellationRequested) return;
            if (Connected || why != _lastWhy) Report(false, why);
            try { await Task.Delay(2000, _stop.Token); } catch (OperationCanceledException) { return; }
        }
    }

    private string? _lastWhy;

    private void Report(bool connected, string text)
    {
        Connected = connected;
        _lastWhy = connected ? null : text;
        StatusChanged?.Invoke(connected, text);
        ItemChanged?.Invoke(""); // every button redraws: values are unknown while disconnected
    }

    private async Task Listen()
    {
        await LoadItems();
        using var request = new HttpRequestMessage(HttpMethod.Get, _baseUrl + "/api/events");
        using var response = await _http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, _stop.Token);
        response.EnsureSuccessStatusCode();
        using var reader = new StreamReader(await response.Content.ReadAsStreamAsync(_stop.Token));
        Report(true, "Connected.");

        string kind = "";
        while (await reader.ReadLineAsync(_stop.Token) is { } line)
        {
            if (line.StartsWith("event: ")) kind = line[7..];
            else if (line.StartsWith("data: "))
            {
                if (kind == "item") Update(line[6..]);
                else if (kind == "catalog") await LoadItems();
            }
        }
    }

    private async Task LoadItems()
    {
        var items = JsonSerializer.Deserialize<RemoteItem[]>(await _http.GetStringAsync(_baseUrl + "/api/items", _stop.Token), Json) ?? [];
        var ids = items.Select(i => i.Id).ToHashSet();
        foreach (var gone in _items.Keys.Where(k => !ids.Contains(k)).ToArray()) _items.TryRemove(gone, out _);
        foreach (var item in items) _items[item.Id] = item;
        CatalogChanged?.Invoke();
    }

    private void Update(string json)
    {
        try
        {
            if (JsonSerializer.Deserialize<RemoteItem>(json, Json) is not { Id: not null } item) return;
            _items[item.Id] = item;
            ItemChanged?.Invoke(item.Id);
        }
        catch (JsonException) { }
    }

    private sealed record Settings(bool Enabled, int Port, string Token);

    private static Settings? ReadSettings()
    {
        try
        {
            return File.Exists(SettingsFile) ? JsonSerializer.Deserialize<Settings>(File.ReadAllText(SettingsFile), Json) : null;
        }
        catch (Exception ex) when (ex is IOException or JsonException or UnauthorizedAccessException)
        {
            return null;
        }
    }
}
