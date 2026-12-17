using System.Windows.Media;
using PowerAim.AI;
using PowerAim.Config;
using PowerAim.Types;

namespace PowerAim.App.Tests;

/// <summary>The ESP outlines the areas of every enabled trigger and the aim region in use, each in its own colour.</summary>
public class EspAreasTests
{
    private static readonly RelativeRect Head = new(0.5f, 0.2f, 0.25f, 0.05f), Chest = new(0.6f, 0.3f, 0.2f, 0.3f),
        Begin = new(0.9f, 0.9f, 0.05f, 0.05f), Aim = new(0.4f, 0.1f, 0.3f, 0.1f);

    private static AppConfig Config()
    {
        var cfg = new AppConfig();
        cfg.Triggers.Clear();
        cfg.Triggers.Add(new ActionTrigger { Enabled = true, ExecutionIntersectionCheck = TriggerCheck.HeadIntersectingCenter, ExecutionIntersectionArea = Head, AreaColor = Colors.Red });
        cfg.Triggers.Add(new ActionTrigger { Enabled = true, ExecutionIntersectionCheck = TriggerCheck.Rule, ExecutionIntersectionArea = Chest, AreaColor = Colors.Yellow,
            ChargeMode = true, BeginIntersectionCheck = TriggerCheck.HeadIntersectingCenter, BeginIntersectionArea = Begin });
        cfg.Triggers.Add(new ActionTrigger { Enabled = false, ExecutionIntersectionCheck = TriggerCheck.HeadIntersectingCenter });             // off
        cfg.Triggers.Add(new ActionTrigger { Enabled = true, ExecutionIntersectionCheck = TriggerCheck.IntersectingCenter });                 // whole box: no area
        cfg.Triggers.Add(new ActionTrigger { Enabled = true, NeedsDetection = false, ExecutionIntersectionCheck = TriggerCheck.HeadIntersectingCenter }); // key only

        var profile = new AimProfile { AimRegion = Aim, AreaColor = Colors.Blue };
        cfg.AimSettings.Profiles.Add(profile);
        cfg.AimSettings.ActiveProfileId = profile.Id;
        return cfg;
    }

    [Fact]
    public void Every_enabled_trigger_that_checks_an_area_is_outlined_in_its_colour()
    {
        var cfg = Config();
        cfg.ToggleState.ShowTriggerHeadArea = true;
        cfg.ToggleState.ShowAimArea = false;

        Assert.Equal([new EspArea(Head, Colors.Red), new EspArea(Chest, Colors.Yellow), new EspArea(Begin, Colors.Yellow)],
            EspAreas.Current(cfg));
    }

    [Fact]
    public void The_aim_region_of_the_profile_in_use_is_outlined_when_asked_for()
    {
        var cfg = Config();
        cfg.ToggleState.ShowTriggerHeadArea = false;
        cfg.ToggleState.ShowAimArea = true;
        Assert.Equal([new EspArea(Aim, Colors.Blue)], EspAreas.Current(cfg));

        cfg.ToggleState.ShowTriggerHeadArea = true;
        Assert.Equal(4, EspAreas.Current(cfg).Count);

        cfg.ToggleState.ShowTriggerHeadArea = cfg.ToggleState.ShowAimArea = false;
        Assert.Empty(EspAreas.Current(cfg));
    }

    [Fact]
    public void The_colours_survive_saving_and_loading()
    {
        var cfg = Config();
        var loaded = System.Text.Json.JsonSerializer.Deserialize<AppConfig>(System.Text.Json.JsonSerializer.Serialize(cfg))!;

        Assert.Equal(Colors.Red, loaded.Triggers[0].AreaColor);
        Assert.Equal(Colors.Blue, loaded.AimSettings.Profiles[^1].AreaColor);
        Assert.Equal(EspAreas.TriggerDefault, new ActionTrigger().AreaColor);
        Assert.Equal(EspAreas.AimDefault, new AimProfile().AreaColor);
    }
}
