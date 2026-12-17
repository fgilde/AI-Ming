using System.Text.Json;
using System.Text.Json.Nodes;
using PowerAim.AI;
using PowerAim.Config;

namespace PowerAim.App.Tests;

/// <summary>Minimum confidence per aim profile, per trigger and for the ESP, instead of one global value.</summary>
public class DetectionConfidenceTests
{
    private static AppConfig Config(double aim, double trigger, double esp)
    {
        var cfg = new AppConfig();
        cfg.AimSettings.Profiles.Add(new AimProfile { MinConfidence = aim });
        cfg.Triggers.Clear();
        cfg.Triggers.Add(new ActionTrigger { Enabled = true, MinConfidence = trigger });
        cfg.SliderSettings.ESPMinimumConfidence = esp;
        cfg.ToggleState.AimAssist = cfg.ToggleState.AutoTrigger = cfg.ToggleState.ShowDetectedPlayer = true;
        return cfg;
    }

    [Fact]
    public void The_model_output_is_cut_at_the_lowest_value_a_consumer_that_is_on_asks_for()
    {
        var cfg = Config(aim: 50, trigger: 60, esp: 30);
        Assert.Equal(30, DetectionConfidence.Floor(cfg));

        cfg.ToggleState.ShowDetectedPlayer = false; // ESP off: its low value costs nothing
        Assert.Equal(50, DetectionConfidence.Floor(cfg));

        cfg.ToggleState.AimAssist = false;
        Assert.Equal(60, DetectionConfidence.Floor(cfg));

        cfg.Triggers[0].Enabled = false;            // nothing left that uses detections
        Assert.Equal(DetectionConfidence.Default, DetectionConfidence.Floor(cfg));
    }

    [Fact]
    public void A_consumer_drops_what_is_below_its_own_value()
    {
        Prediction[] frame = [new() { Confidence = 0.52f }, new() { Confidence = 0.61f }];

        Assert.Same(frame, DetectionConfidence.AtLeast(frame, 50));           // aim at 50 %: both
        Assert.Equal(0.61f, Assert.Single(DetectionConfidence.AtLeast(frame, 60)).Confidence); // trigger at 60 %: one
        Assert.Empty(DetectionConfidence.AtLeast(frame, 70));
    }

    [Fact]
    public void A_config_with_the_old_global_value_hands_it_to_every_profile_trigger_and_the_esp()
    {
        var old = Config(aim: 45, trigger: 45, esp: 45);
        var json = JsonNode.Parse(JsonSerializer.Serialize(old))!;
        Assert.Null(json["SliderSettings"]!["AIMinimumConfidence"]);          // not written by a new config
        json["SliderSettings"]!["AIMinimumConfidence"] = 62;

        var loaded = JsonSerializer.Deserialize<AppConfig>(json.ToJsonString())!;
        loaded.MigrateGlobalConfidence();

        Assert.All(loaded.AimSettings.Profiles, p => Assert.Equal(62, p.MinConfidence));
        Assert.All(loaded.Triggers, t => Assert.Equal(62, t.MinConfidence));
        Assert.Equal(62, loaded.SliderSettings.ESPMinimumConfidence);

        loaded.AimSettings.Profiles[0].MinConfidence = 50;                    // the user's own value afterwards
        loaded.MigrateGlobalConfidence();
        Assert.Equal(50, loaded.AimSettings.Profiles[0].MinConfidence);
    }

    [Fact]
    public void The_old_global_trigger_minimum_moves_into_the_trigger_bindings_without_a_range()
    {
        const string old = """
            {"SliderSettings":{"GamepadMinimumLT":0.5,"GamepadMinimumRT":0.7},
             "Keys":[{"Key":"LT","Device":3,"MinValue":null,"MaxValue":null},
                     {"Key":"LT","Device":3,"MinValue":0.2,"MaxValue":null},
                     {"Key":"RT","Device":3,"MinValue":null,"MaxValue":null},
                     {"Key":"LT","Device":1,"MinValue":null,"MaxValue":null}]}
            """;

        var json = JsonNode.Parse(LegacyInputBindingMigration.MigrateTriggerMinimums(old))!;
        var keys = json["Keys"]!.AsArray();

        Assert.Equal(0.5, keys[0]!["MinValue"]!.GetValue<double>());          // LT without a range: the old 0.5
        Assert.Equal(0.2, keys[1]!["MinValue"]!.GetValue<double>());          // its own range stays
        Assert.Null(keys[2]!["MinValue"]);                                    // RT was at the fixed 0.7
        Assert.Null(keys[3]!["MinValue"]);                                    // a keyboard key named LT
        Assert.Empty(json["SliderSettings"]!.AsObject());
    }
}
