using System.IO;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Net.Sockets;
using System.Text.Json;
using PowerAim.Remote;

namespace PowerAim.App.Tests;

/// <summary>The remote control answers a device on this machine that has the token, and nobody else.</summary>
public class RemoteServerTests : IDisposable
{
    private readonly RemoteSettings _settings;
    private readonly RemoteServer _server;
    private readonly HttpClient _http = new();
    private double _toggle, _slider = 50, _hidden;
    private int _runs;

    public RemoteServerTests()
    {
        using (var probe = new TcpListener(IPAddress.Loopback, 0))
        {
            probe.Start();
            _settings = new RemoteSettings { Enabled = true, Token = "secret", Port = ((IPEndPoint)probe.LocalEndpoint).Port };
        }
        _settings.Blocked.Add("hidden");
        _server = new RemoteServer(_settings, () =>
        [
            new("toggle", RemoteKind.Toggle, "g", "A toggle", () => _toggle, v => _toggle = v),
            new("slider", RemoteKind.Slider, "g", "A slider", () => _slider, v => _slider = v, Min: 0, Max: 100, Step: 5, Decimals: 1, Unit: "%"),
            new("run", RemoteKind.Command, "g", "A command", () => 0, _ => _runs++),
            new("hidden", RemoteKind.Toggle, "g", "Blocked", () => _hidden, v => _hidden = v),
        ]);
        _server.Apply();
        _http.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", "secret");
    }

    public void Dispose()
    {
        _server.Dispose();
        _http.Dispose();
    }

    private Task<HttpResponseMessage> Post(string path) => _http.PostAsync(_server.BaseUrl + path, null);

    [Fact]
    public async Task It_runs_without_admin_rights_and_refuses_a_request_without_the_token()
    {
        Assert.True(_server.Running, _server.Error);

        using var stranger = new HttpClient();
        Assert.Equal(HttpStatusCode.Unauthorized, (await stranger.GetAsync(_server.BaseUrl + "/api/items")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await stranger.GetAsync(_server.BaseUrl + "/api/items?token=wrong")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await stranger.GetAsync(_server.BaseUrl + "/api/items?token=secret")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await stranger.PostAsync(_server.BaseUrl + "/api/items/toggle/toggle", null)).StatusCode);
        Assert.Equal(0, _toggle);
    }

    [Fact]
    public async Task It_lists_the_allowed_items_with_value_text_and_range()
    {
        var items = JsonDocument.Parse(await _http.GetStringAsync(_server.BaseUrl + "/api/items")).RootElement;

        Assert.Equal(["toggle", "slider", "run"], items.EnumerateArray().Select(i => i.GetProperty("id").GetString()));
        var slider = items[1];
        Assert.Equal("slider", slider.GetProperty("kind").GetString());
        Assert.Equal("50.0 %", slider.GetProperty("text").GetString());
        Assert.Equal(100, slider.GetProperty("max").GetDouble());
        Assert.Equal(5, slider.GetProperty("step").GetDouble());
        Assert.Equal("off", items[0].GetProperty("text").GetString());
    }

    [Fact]
    public async Task A_device_toggles_sets_adjusts_and_runs()
    {
        var answer = await Post("/api/items/toggle/toggle");
        Assert.Equal(HttpStatusCode.OK, answer.StatusCode);
        Assert.Equal(1, _toggle);
        Assert.Equal("on", JsonDocument.Parse(await answer.Content.ReadAsStringAsync()).RootElement.GetProperty("text").GetString());
        await Post("/api/items/toggle/set?value=off");
        Assert.Equal(0, _toggle);

        await Post("/api/items/slider/adjust?steps=-3");
        Assert.Equal(35, _slider);
        await Post("/api/items/slider/adjust?steps=100"); // stays inside the slider's range
        Assert.Equal(100, _slider);
        await Post("/api/items/slider/set?value=12.5");
        Assert.Equal(12.5, _slider);

        await Post("/api/items/run/run");
        Assert.Equal(1, _runs);
    }

    [Fact]
    public async Task What_does_not_fit_changes_nothing()
    {
        Assert.Equal(HttpStatusCode.NotFound, (await Post("/api/items/hidden/toggle")).StatusCode);   // blocked in the page
        Assert.Equal(0, _hidden);
        Assert.Equal(HttpStatusCode.NotFound, (await Post("/api/items/nope/toggle")).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await Post("/api/items/slider/toggle")).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await Post("/api/items/slider/set?value=abc")).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await Post("/api/items/toggle/set")).StatusCode);
        Assert.Equal(50, _slider);
        Assert.Contains(_server.Log, l => l.Status == 404 && l.Request == "POST /api/items/hidden/toggle");
    }

    [Fact]
    public async Task A_listening_device_is_told_about_a_change_made_in_the_app()
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, _server.BaseUrl + "/api/events");
        using var response = await _http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead);
        using var reader = new StreamReader(await response.Content.ReadAsStreamAsync());
        Assert.Equal("event: hello", await reader.ReadLineAsync());
        Assert.Equal(1, _server.Clients);

        _slider = 75; // as if the user moved the slider in the app

        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(5));
        string? line;
        do line = await reader.ReadLineAsync(timeout.Token);
        while (line is not null && !line.StartsWith("data: {\"id\""));
        var item = JsonDocument.Parse(line![6..]).RootElement;
        Assert.Equal("slider", item.GetProperty("id").GetString());
        Assert.Equal(75, item.GetProperty("value").GetDouble());
    }

    [Fact]
    public void Settings_survive_saving_and_a_broken_file_gives_safe_defaults()
    {
        string path = Path.Combine(Path.GetTempPath(), Guid.NewGuid() + ".json");
        try
        {
            _settings.Save(path);
            var loaded = RemoteSettings.Load(path);
            Assert.True(loaded.Enabled);
            Assert.Equal("secret", loaded.Token);
            Assert.Contains("hidden", loaded.Blocked);

            File.WriteAllText(path, "{ not json");
            var fresh = RemoteSettings.Load(path);
            Assert.False(fresh.Enabled);
            Assert.Equal(32, fresh.Token.Length);
        }
        finally { File.Delete(path); }
    }
}
