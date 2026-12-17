using System.IO;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Windows.Forms;
using Nextended.UI.Input;
using Nextended.UI.Input.Gamepad;
using PowerAim.Config;
using PowerAim.Other;

namespace PowerAim.App.Tests;

/// <summary>
///     The ready-made game configs in <c>configs/</c> (and <c>cod.cfg</c>) are generated from the same builders the
///     "simple add" dialogs use, so they follow every improvement there. To rewrite them after a change:
///     <c>$env:POWERAIM_WRITE_GAME_CONFIGS=1; dotnet test --filter GameConfigTests</c>.
/// </summary>
public class GameConfigTests
{
    public GameConfigTests() => TestConfig.Ensure();

    /// <param name="AimWhileFiring">No aim-down-sights key for most weapons: the fire key engages the aim too.</param>
    /// <param name="Ping">Keys that mark an enemy in this game (keyboard/mouse and controller); null = no auto ping.</param>
    private sealed record Game(string File, bool AimWhileFiring = false, bool ThirdPerson = false, StoredInputBinding[]? Ping = null);

    private static readonly StoredInputBinding[] CodPing = [MouseButtons.Middle, GamepadButton.Up];

    private static readonly Game[] Games =
    [
        new("Call of Duty Modern Warfare 4.cfg", Ping: CodPing),
        new("Call of Duty Warzone.cfg", Ping: CodPing),
        new("Call of Duty Black Ops.cfg", Ping: CodPing),
        new("Battlefield 6.cfg", Ping: [Keys.Q, GamepadButton.RightShoulder]),
        new("Delta Force.cfg"),
        new("Splitgate 2.cfg"),
        new("Apex Legends.cfg", Ping: [MouseButtons.Middle, GamepadButton.RightShoulder]),
        new("Counter-Strike 2.cfg", AimWhileFiring: true),
        new("Rainbow Six Siege.cfg"),
        new("Overwatch 2.cfg", AimWhileFiring: true, Ping: [MouseButtons.Middle, GamepadButton.Left]),
        new("The Finals.cfg", Ping: [MouseButtons.Middle]),
        new("PUBG.cfg"),
        new("Rust.cfg"),
        new("Fortnite.cfg", ThirdPerson: true, Ping: [MouseButtons.Middle, GamepadButton.Left]),
        new("Valorant.cfg", AimWhileFiring: true),
    ];

    private static AppConfig Build(Game game, StoreGame store)
    {
        var cfg = new AppConfig { LastLoadedModel = store.Model! };
        cfg.SliderSettings.SuggestedModel = store.Model!;
        // Written as the config-wide value: the app hands it to every aim profile, trigger and the ESP on
        // load, and releases from before the per-profile values read it as it is.
        cfg.SliderSettings.LegacyAIMinimumConfidence = store.Confidence;
        // 1:1 with the model's 640 px input: nothing is scaled down, so small far targets stay visible.
        cfg.SliderSettings.FOVSize = 640;
        cfg.AISettings.ThirdPerson = game.ThirdPerson;
        cfg.ToggleState.AimAssist = true;
        cfg.ToggleState.AutoTrigger = true;
        cfg.ToggleState.AntiRecoil = false; // the pull depends on the weapon: prepared, switched on by the user

        // ---- aim: head, human feel, keys for mouse AND controller
        var head = AimSimpleSetup.Build(new AimProfile { Name = "Head (natural)" }, SimpleAimDevice.Mouse, SimpleAimTarget.Head, SimpleAimFeel.Natural);
        head.AimKeyBindings = game.AimWhileFiring
            ? [MouseButtons.Left, GamepadSlider.RightTrigger, MouseButtons.Right, GamepadSlider.LeftTrigger]
            : [MouseButtons.Right, GamepadSlider.LeftTrigger];
        cfg.AimSettings.Profiles = [head];
        cfg.AimSettings.ActiveProfileId = head.Id;
        cfg.AimSettings.SchemaVersion = 2;

        // ---- triggers
        var fire = TriggerSimpleSetup.Build(new ActionTrigger { Name = "Fire on head" }, SimpleTriggerKind.ShootHead,
            SimpleTriggerWhen.WhileAiming, SimpleTriggerFire.Hold, SimpleAimFeel.Natural);
        // Without an aim key there is nothing to hold that says "shoot for me": the user switches it on deliberately.
        fire.Enabled = !game.AimWhileFiring;
        cfg.Triggers = [fire];
        if (game.Ping != null)
        {
            var ping = TriggerSimpleSetup.Build(new ActionTrigger { Name = "Ping enemy" }, SimpleTriggerKind.Ping,
                game.AimWhileFiring ? SimpleTriggerWhen.Always : SimpleTriggerWhen.WhileAiming, SimpleTriggerFire.Tap, SimpleAimFeel.Natural);
            ping.Actions = [.. game.Ping];
            cfg.Triggers.Add(ping);
        }

        // ---- anti-recoil
        var pull = AntiRecoilSimpleSetup.Build(new AntiRecoilProfile { Name = "Steady pull" }, SimpleRecoilMethod.Fixed, SimpleRecoilStrength.Medium);
        cfg.AntiRecoilSettings.Profiles = [pull];
        cfg.AntiRecoilSettings.ActiveProfileId = pull.Id;
        cfg.AntiRecoilSettings.SchemaVersion = 1;
        return cfg;
    }

    /// <summary>The config as a file: without what belongs to the machine it was generated on.</summary>
    private static string Serialize(AppConfig cfg)
    {
        var node = JsonNode.Parse(JsonSerializer.Serialize(cfg))!.AsObject();
        node.Remove(nameof(AppConfig.CaptureSource));
        node.Remove(nameof(AppConfig.Path));
        return node.ToJsonString(new JsonSerializerOptions { WriteIndented = true });
    }

    private static string RepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir != null && !File.Exists(Path.Combine(dir.FullName, "PowerAim.sln"))) dir = dir.Parent;
        return dir?.FullName ?? throw new InvalidOperationException("repo root not found");
    }

    private static StoreCatalog Catalog() => StoreCatalog.Parse(File.ReadAllText(Path.Combine(RepoRoot(), "store", "catalog.json")));

    [Fact]
    public void Write_the_game_configs_when_asked()
    {
        if (Environment.GetEnvironmentVariable("POWERAIM_WRITE_GAME_CONFIGS") != "1") return;
        string root = RepoRoot();
        var catalog = Catalog();
        foreach (var game in Games)
            File.WriteAllText(Path.Combine(root, "configs", game.File), Serialize(Build(game, catalog.GameFor(game.File)!)));

        // cod.cfg: the Modern Warfare 4 config with the owner's own machine setup (fg-default.cfg), ready to test.
        string own = Path.Combine(root, "fg-default.cfg");
        if (!File.Exists(own)) return;
        var cod = JsonNode.Parse(StoreConfig.AdoptLocalSetup(
            File.ReadAllText(Path.Combine(root, "configs", Games[0].File)), File.ReadAllText(own)))!.AsObject();
        // The game ignores the first few percent of stick travel (Call of Duty: 5 % by default). Without this
        // small corrections and the anti-recoil pull never reach the game.
        if (cod["ControllerSettings"]!["GameDeadzonePct"]!.GetValue<double>() == 0)
            cod["ControllerSettings"]!["GameDeadzonePct"] = 5;
        // On for the test drive, so the pull is visible at once; its strength is the first thing to tune per weapon.
        cod["ToggleState"]!["AntiRecoil"] = true;
        File.WriteAllText(Path.Combine(root, "cod.cfg"), cod.ToJsonString(new JsonSerializerOptions { WriteIndented = true }));
    }

    [Fact]
    public void Every_config_the_catalog_offers_is_in_the_repo_and_set_up_for_its_model()
    {
        string root = RepoRoot();
        var offered = Catalog().Games.Where(g => g.Config != null).ToList();
        Assert.Equal(Games.Select(g => g.File).Order(), offered.Select(g => g.Config!).Order());

        foreach (var game in offered)
        {
            var cfg = JsonSerializer.Deserialize<AppConfig>(File.ReadAllText(Path.Combine(root, "configs", game.Config!)))!;
            Assert.Equal(game.Model, cfg.LastLoadedModel);
            Assert.Equal(game.Model, cfg.SuggestedModelName);
            cfg.MigrateGlobalConfidence();
            Assert.All(cfg.AimSettings.Profiles, p => Assert.Equal(game.Confidence, p.MinConfidence));
            Assert.All(cfg.Triggers, t => Assert.Equal(game.Confidence, t.MinConfidence));
            Assert.Equal(game.Confidence, cfg.SliderSettings.ESPMinimumConfidence);
            Assert.True(File.Exists(Path.Combine(root, "models", game.Model!)), game.Model);

            var aim = Assert.Single(cfg.AimSettings.Profiles);
            Assert.True(aim is { Enabled: true, HasAimKey: true });
            Assert.Equal(aim.Id, cfg.AimSettings.ActiveProfileId);
            // One profile serves mouse and controller.
            Assert.Contains(aim.AimKeyBindings, k => k.Equals((StoredInputBinding)MouseButtons.Right));
            Assert.Contains(aim.AimKeyBindings, k => k.Equals((StoredInputBinding)GamepadSlider.LeftTrigger));
            Assert.All(cfg.Triggers, t => Assert.True(t.IsValid));
        }
    }

    [Fact]
    public void The_bundled_catalog_is_the_one_in_the_repo()
        => Assert.Equal(Catalog().Games.Select(g => g.Name), StoreCatalog.Bundled().Games.Select(g => g.Name));

    // ---- catalog and config rules ----

    [Theory]
    [InlineData("Modern Warfare 4 (10K) by PowerAim.onnx", "Call of Duty: Modern Warfare 4")]
    [InlineData("Modern Warfare 4 V2 (15.4K) by PowerAim.onnx", "Call of Duty: Modern Warfare 4")]
    [InlineData("Warzone_V3_Ruje.onnx", "Call of Duty: Warzone")]
    [InlineData("COD_Nametag_2d136c0a.onnx", "Call of Duty")]
    [InlineData("FortBlox by .Saturn.onnx", "Roblox")]
    [InlineData("Fortnite by hogthewog.onnx", "Fortnite")]
    [InlineData("Universal ROBLOX Model by whoswhip.onnx", "Roblox")]
    [InlineData("Universal_Hamsta_v4.onnx", "Universal")]
    [InlineData("Call of Duty Warzone.cfg", "Call of Duty: Warzone")]
    public void A_file_lands_in_its_game(string file, string game)
        => Assert.Equal(game, Catalog().GameFor(file)?.Name);

    [Fact]
    public void A_file_of_no_known_game_has_none()
        => Assert.Null(Catalog().GameFor("1v1.lol by uuid.onnx"));

    [Theory]
    [InlineData("a.onnx", "b.onnx", "a.onnx,b.onnx", "a.onnx", null)]  // what the config last ran wins
    [InlineData("a.onnx", "b.onnx", "b.onnx", "b.onnx", null)]         // else what it recommends
    [InlineData("a.onnx", "b.onnx", "", null, "b.onnx")]               // nothing installed: offer the recommended one
    [InlineData("a.onnx", "", "", null, "a.onnx")]
    [InlineData("N/A", "", "x.onnx", null, null)]
    public void A_config_picks_its_model(string last, string suggested, string installed, string? load, string? missing)
        => Assert.Equal((load, missing), ConfigModel.Pick(last, suggested, installed.Split(',').Contains));

    [Fact]
    public void A_store_config_keeps_this_machines_setup_and_takes_the_games_settings()
    {
        const string store = """{"CaptureSource":{"Title":"theirs"},"ControllerSettings":{"GameDeadzonePct":0},"DropdownState":{"MouseMovementMethod":0,"PredictionMethod":2},"SliderSettings":{"AIMinimumConfidence":45,"MaxInferenceFPS":0},"Triggers":[1]}""";
        const string mine = """{"CaptureSource":{"Title":"mine"},"ControllerSettings":{"GameDeadzonePct":7},"DropdownState":{"MouseMovementMethod":5,"PredictionMethod":0},"SliderSettings":{"AIMinimumConfidence":20,"MaxInferenceFPS":120},"Triggers":[]}""";

        var merged = JsonNode.Parse(StoreConfig.AdoptLocalSetup(store, mine))!;

        Assert.Equal("mine", merged["CaptureSource"]!["Title"]!.GetValue<string>());
        Assert.Equal(7, merged["ControllerSettings"]!["GameDeadzonePct"]!.GetValue<int>());
        Assert.Equal(5, merged["DropdownState"]!["MouseMovementMethod"]!.GetValue<int>());
        Assert.Equal(120, merged["SliderSettings"]!["MaxInferenceFPS"]!.GetValue<int>());
        // the game's part stays
        Assert.Equal(2, merged["DropdownState"]!["PredictionMethod"]!.GetValue<int>());
        Assert.Equal(45, merged["SliderSettings"]!["AIMinimumConfidence"]!.GetValue<int>());
        Assert.Single(merged["Triggers"]!.AsArray());
    }
}
